using System.Collections.Concurrent;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Channels;
using Microsoft.Extensions.Logging;
using PartyElephant.Server.Contracts;
using SIPSorcery.Net;
using SIPSorcery.Sys;

namespace PartyElephant.Server.Transport;

/// <summary>Direct WebRTC data channels with phones (SIPSorcery). The phone offers over its signaling socket
/// (PROTOCOL §5.3) with two channels: "msg" (reliable, ordered: all game messages) and "in" (unordered, no
/// retransmits: input packets and other droppable data). ConnIds: "webrtc:&lt;id&gt;".</summary>
public sealed partial class WebRtcPhoneTransport : IPhoneTransport, IDisposable
{
    public const string Prefix = "webrtc:";
    private readonly SinkAccessor _sink;
    private readonly PhoneTransportOptions _opt;
    private readonly ILogger<WebRtcPhoneTransport> _log;
    private readonly ConcurrentDictionary<string, Session> _byConn = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, Session> _byPc = new(StringComparer.Ordinal);
    private readonly (IPAddress Net, int Bits)? _preferred;
    private readonly List<(IPAddress Net, int Bits)?> _excluded;
    private readonly PortRange? _ports;
    private long _counter;
    private volatile CandidatePolicy? _policy;
    private long _policyAt;          // Environment.TickCount64 of the last snapshot
    private volatile bool _policyDirty = true;
    private volatile IPAddress? _upstreamAddress;

    public WebRtcPhoneTransport(SinkAccessor sink, PhoneTransportOptions opt, ILogger<WebRtcPhoneTransport> log)
    {
        _sink = sink;
        _opt = opt;
        _log = log;
        _preferred = ParseSubnet(opt.PreferredSubnet);
        _excluded = opt.ExcludedSubnets.Select(ParseSubnet).Where(x => x is not null).ToList();
        if (opt.UdpPortMin > 0 && opt.UdpPortMax >= opt.UdpPortMin) _ports = new PortRange(opt.UdpPortMin, opt.UdpPortMax, true, null);
        NetworkChange.NetworkAddressChanged += OnAddressChanged;
    }

    /// <summary>The laptop's address on its upstream link (provider phone's hotspot / tether), e.g. from
    /// NetworkStatus.UpstreamAddress. Optional: interfaces with an IPv4 default gateway count as upstream anyway.
    /// Its host candidate gets the second-highest priority (after the game hotspot).</summary>
    public string? UpstreamAddress
    {
        get => _upstreamAddress?.ToString();
        set { _upstreamAddress = IPAddress.TryParse(value, out var a) ? a : null; _policyDirty = true; }
    }

    private void OnAddressChanged(object? sender, EventArgs e) => _policyDirty = true;

    /// <summary>Current interface policy; re-read after any address change (and at most every 10 s otherwise),
    /// clearing SIPSorcery's own address cache at the same time so new interfaces become candidates.</summary>
    internal CandidatePolicy CurrentPolicy()
    {
        var p = _policy;
        if (p is not null && !_policyDirty && Environment.TickCount64 - Interlocked.Read(ref _policyAt) < 10_000) return p;
        _policyDirty = false;
        p = new CandidatePolicy(CandidatePolicy.Snapshot(), _opt.ExcludedInterfacePatterns ?? CandidatePolicy.DefaultVirtualPatterns,
            a => _excluded.Any(x => InSubnet(a, x)), a => InSubnet(a, _preferred), _upstreamAddress);
        if (!CandidatePolicy.ResetLibraryAddressCache()) _log.LogDebug("SIPSorcery address cache not found; new interfaces need a restart");
        var old = _policy;
        _policy = p;
        Interlocked.Exchange(ref _policyAt, Environment.TickCount64);
        if (old is null || !old.Usable.SetEquals(p.Usable))
            _log.LogInformation("webrtc host candidates: {Usable} (upstream {Upstream})",
                string.Join(", ", p.Usable), p.Upstream.Count == 0 ? "none" : string.Join(", ", p.Upstream));
        return p;
    }

    public string Kind => "webrtc";
    public bool Owns(string connId) => connId.StartsWith(Prefix, StringComparison.Ordinal);
    public int Count => _byConn.Values.Count(s => s.Connected);

    public void Send(string connId, object message)
    {
        if (_byConn.TryGetValue(connId, out var s)) s.Enqueue(MessageCodec.Serialize(message), reliable: true);
    }

    public void SendUnreliable(string connId, object message)
    {
        if (_byConn.TryGetValue(connId, out var s)) s.Enqueue(MessageCodec.Serialize(message), reliable: false);
    }

    public void Close(string connId, string reason)
    {
        if (!_byConn.TryGetValue(connId, out var s)) return;
        s.Enqueue(Bye(reason), reliable: true);
        _ = Task.Delay(500).ContinueWith(_ => s.Teardown("closed by game"), TaskScheduler.Default);
    }

    private static byte[] Bye(string reason) =>
        JsonSerializer.SerializeToUtf8Bytes(new { t = "_bye", reason }, MessageCodec.SerializerOptions);

    // ---------------------------------------------------------------- signaling

    internal void Signal(PeerInfo peer, JsonElement s)
    {
        if (!_opt.EnableWebRtc) { SendSig(peer, new { type = "unavailable" }); return; }
        if (!s.TryGetProperty("type", out var typeEl) || typeEl.ValueKind != JsonValueKind.String) return;
        var pcId = s.TryGetProperty("pc", out var pcEl) && pcEl.ValueKind == JsonValueKind.String ? pcEl.GetString()! : "";
        if (pcId.Length is 0 or > 64) return;
        var key = peer.Uplink.Kind + "/" + pcId;
        switch (typeEl.GetString())
        {
            case "offer":
                var sdp = s.TryGetProperty("sdp", out var sdpEl) && sdpEl.ValueKind == JsonValueKind.String ? sdpEl.GetString()! : "";
                if (sdp.Length is 0 or > 32 * 1024) return;
                _ = Task.Run(() => AnswerAsync(peer, pcId, key, sdp));
                break;
            case "cand":
                if (!_byPc.TryGetValue(key, out var session)) return;
                var cand = s.TryGetProperty("candidate", out var c) && c.ValueKind == JsonValueKind.String ? c.GetString()! : "";
                if (cand.Length is 0 or > 1024) return; // empty = end of candidates
                if (IsUnusableRemote(cand)) return;
                session.AddRemoteCandidate(new RTCIceCandidateInit
                {
                    candidate = cand,
                    sdpMid = s.TryGetProperty("sdpMid", out var mid) && mid.ValueKind == JsonValueKind.String ? mid.GetString() : "0",
                    sdpMLineIndex = s.TryGetProperty("sdpMLineIndex", out var idx) && idx.TryGetUInt16(out var i) ? i : (ushort)0,
                });
                break;
            case "close":
                if (_byPc.TryGetValue(key, out var old)) old.Teardown("phone closed");
                break;
        }
    }

    /// <summary>The phone's signaling socket went away. Channels already open keep working; pending ones stop.</summary>
    internal void PeerGone(PeerInfo peer)
    {
        foreach (var s in _byPc.Values)
            if (ReferenceEquals(s.Peer.Uplink, peer.Uplink) && s.Peer.Peer == peer.Peer && !s.Connected) s.Teardown("signaling closed");
    }

    private void SendSig(PeerInfo peer, object payload) =>
        peer.Uplink.SendToPeer(peer.Peer, "sig", "s", JsonSerializer.SerializeToUtf8Bytes(payload, MessageCodec.SerializerOptions));

    private async Task AnswerAsync(PeerInfo peer, string pcId, string key, string sdp)
    {
        try
        {
            if (_byPc.TryRemove(key, out var previous)) previous.Teardown("replaced by a new offer");
            if (_byPc.Count >= _opt.MaxWebRtcSessions) { SendSig(peer, new { type = "unavailable", pc = pcId, reason = "full" }); return; }

            CurrentPolicy(); // refreshes SIPSorcery's address list before it gathers host candidates
            var config = new RTCConfiguration
            {
                iceServers = _opt.IceServers.Select(u => new RTCIceServer { urls = u }).ToList(),
                // Every interface: the game hotspot is never the default-route interface, and the provider phone
                // reaches the laptop over the upstream link (its own hotspot / tether). AdjustCandidate filters.
                X_ICEIncludeAllInterfaceAddresses = true,
            };
            var pc = new RTCPeerConnection(config, 0, _ports, false);
            var connId = Prefix + Interlocked.Increment(ref _counter).ToString("x") + "-" + pcId[..Math.Min(8, pcId.Length)];
            var session = new Session(this, peer, pcId, key, connId, pc);
            _byPc[key] = session;
            session.Wire();

            sdp = string.Join("\r\n", sdp.Split('\n').Select(l => l.TrimEnd('\r'))
                .Where(l => l.Length > 0 && !(l.StartsWith("a=candidate:", StringComparison.Ordinal) && IsUnusableRemote(l)))) + "\r\n";
            var result = pc.setRemoteDescription(new RTCSessionDescriptionInit { type = RTCSdpType.offer, sdp = sdp });
            if (result != SetDescriptionResultEnum.OK)
            {
                _log.LogInformation("webrtc offer rejected: {Result}", result);
                SendSig(peer, new { type = "unavailable", pc = pcId, reason = result.ToString() });
                session.Teardown("bad offer");
                return;
            }
            var answer = pc.createAnswer(null);
            await pc.setLocalDescription(answer);
            SendSig(peer, new { type = "answer", pc = pcId, sdp = AdjustSdp(answer.sdp) });
            _ = Task.Delay(TimeSpan.FromSeconds(30)).ContinueWith(_ => { if (!session.Connected) session.Teardown("connect timeout"); }, TaskScheduler.Default);
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "webrtc answer failed");
            SendSig(peer, new { type = "unavailable", pc = pcId, reason = "error" });
        }
    }

    // ---------------------------------------------------------------- candidate preference

    // SDP lines read "a=candidate:…"; SIPSorcery's trickled RTCIceCandidate.candidate has no "candidate:" prefix,
    // browsers require it. Groups: 1 a=, 2 foundation, 3 component, 4 transport, 5 priority, 6 address, 7 port, 8 type, 9 rest.
    [GeneratedRegex(@"^(a=)?(?:candidate:)?(\S+) (\d+) (\S+) (\d+) (\S+) (\d+) typ (\S+)(.*)$")]
    private static partial Regex CandidateLine();

    /// <summary>For the laptop's own candidates: normalizes to "candidate:…", drops loopback, link-local, excluded
    /// subnets and addresses of virtual/tunnel adapters (<see cref="CandidatePolicy"/>), and orders host candidates:
    /// game hotspot first, then the upstream link (provider phone), other IPv4, IPv6. Null = drop.</summary>
    internal string? AdjustCandidate(string line) => AdjustCandidate(line, CurrentPolicy());

    internal string? AdjustCandidate(string line, CandidatePolicy policy)
    {
        var m = CandidateLine().Match(line);
        if (!m.Success) return null;
        var prefix = m.Groups[1].Value + "candidate:";
        var priority = m.Groups[5].Value;
        if (IPAddress.TryParse(m.Groups[6].Value, out var ip)) // else an mDNS name: keep as is
        {
            if (IsUnusable(ip)) return null;
            var type = m.Groups[8].Value;
            if (type == "host" && !policy.IsUsable(ip)) return null; // virtual / tunnel adapter
            if (type == "host")
            {
                var component = int.Parse(m.Groups[3].Value);
                var localPref = InSubnet(ip, _preferred) ? 65535
                    : policy.IsUpstream(ip) ? 60000
                    : ip.AddressFamily == AddressFamily.InterNetwork ? 40000 : 30000;
                priority = ((126L << 24) | ((long)localPref << 8) | (long)(256 - component)).ToString();
            }
        }
        return $"{prefix}{m.Groups[2].Value} {m.Groups[3].Value} {m.Groups[4].Value} {priority} {m.Groups[6].Value} {m.Groups[7].Value} typ {m.Groups[8].Value}{m.Groups[9].Value}";
    }

    /// <summary>A remote (phone) candidate the laptop should not try: excluded tunnel ranges, loopback, link-local.</summary>
    internal bool IsUnusableRemote(string candidate)
    {
        var m = CandidateLine().Match(candidate);
        return m.Success && IPAddress.TryParse(m.Groups[6].Value, out var ip) && IsUnusable(ip);
    }

    private bool IsUnusable(IPAddress ip) =>
        IPAddress.IsLoopback(ip) || ip.IsIPv6LinkLocal
        || (ip.AddressFamily == AddressFamily.InterNetwork && ip.GetAddressBytes() is [169, 254, ..])
        || _excluded.Any(x => InSubnet(ip, x));

    private string AdjustSdp(string sdp)
    {
        var sb = new StringBuilder(sdp.Length);
        foreach (var raw in sdp.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (line.Length == 0) continue;
            var adjusted = line.StartsWith("a=candidate:", StringComparison.Ordinal) ? AdjustCandidate(line) : line;
            if (adjusted is not null) sb.Append(adjusted).Append("\r\n");
        }
        return sb.ToString();
    }

    private static bool InSubnet(IPAddress ip, (IPAddress Net, int Bits)? subnet)
    {
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        if (subnet is not { } p || ip.AddressFamily != p.Net.AddressFamily) return false;
        var a = ip.GetAddressBytes();
        var b = p.Net.GetAddressBytes();
        for (int bit = 0; bit < p.Bits; bit++)
        {
            int mask = 0x80 >> (bit % 8);
            if ((a[bit / 8] & mask) != (b[bit / 8] & mask)) return false;
        }
        return true;
    }

    private static (IPAddress, int)? ParseSubnet(string? cidr)
    {
        var parts = cidr?.Split('/');
        return parts is [var a, var b] && IPAddress.TryParse(a, out var ip) && int.TryParse(b, out var bits) ? (ip, bits) : null;
    }

    public void Dispose()
    {
        NetworkChange.NetworkAddressChanged -= OnAddressChanged;
        foreach (var s in _byPc.Values) s.Teardown("shutdown");
    }


    // ---------------------------------------------------------------- one phone connection

    /// <summary>One phone's peer connection. SIPSorcery raises its events on its own network threads, which must
    /// never block (a blocked SCTP thread stalls the whole connection), so everything for the server — connected,
    /// messages, disconnected — goes through one queue and is delivered in order by a single task.</summary>
    private sealed class Session(WebRtcPhoneTransport owner, PeerInfo peer, string pcId, string key, string connId, RTCPeerConnection pc)
    {
        private readonly object _gate = new();
        private readonly Channel<(byte[] Data, bool Reliable)> _out = Channel.CreateBounded<(byte[], bool)>(
            new BoundedChannelOptions(2048) { SingleReader = true, FullMode = BoundedChannelFullMode.Wait });
        private readonly Channel<Action<IPhoneLinkSink>> _deliver = Channel.CreateBounded<Action<IPhoneLinkSink>>(
            new BoundedChannelOptions(4096) { SingleReader = true, FullMode = BoundedChannelFullMode.Wait });
        private readonly TokenBucket _rate = new(240, 480);
        private RTCDataChannel? _msg, _in;
        private int _torn;
        private int _drops;
        private bool _announced;                    // guarded by _gate
        private List<JsonElement>? _early = [];     // arrived before the "msg" channel opened; guarded by _gate

        public PeerInfo Peer { get; } = peer;
        public bool Connected { get; private set; }

        public void Wire()
        {
            pc.onicecandidate += c =>
            {
                if (c is null || Volatile.Read(ref _torn) != 0) return;
                var line = owner.AdjustCandidate(c.candidate);
                if (line is null) return;
                owner.SendSig(Peer, new { type = "cand", pc = pcId, candidate = line, sdpMid = c.sdpMid ?? "0", sdpMLineIndex = c.sdpMLineIndex });
            };
            pc.onconnectionstatechange += state =>
            {
                if (state is RTCPeerConnectionState.failed or RTCPeerConnectionState.closed) Teardown("connection " + state);
            };
            pc.ondatachannel += dc =>
            {
                dc.onmessage += OnMessage;
                dc.onclose += () => { if (dc.label == "msg") Teardown("channel closed"); };
                dc.onopen += () => ChannelOpen(dc);
                if (dc.readyState == RTCDataChannelState.open) ChannelOpen(dc);
            };
        }

        public void AddRemoteCandidate(RTCIceCandidateInit c)
        {
            try { pc.addIceCandidate(c); }
            catch (Exception ex) { owner._log.LogDebug(ex, "bad remote candidate"); }
        }

        private void ChannelOpen(RTCDataChannel dc)
        {
            List<JsonElement>? early;
            lock (_gate)
            {
                if (_torn != 0) return;
                if (dc.label == "in") { _in = dc; return; }
                if (dc.label != "msg" || _msg is not null) return;
                _msg = dc;
                Connected = true;
                _announced = true;
                early = _early;
                _early = null;
                string? ip = null, via = null;
                try
                {
                    var ne = pc.GetRtpChannel()?.NominatedEntry;
                    ip = ne?.RemoteCandidate?.DestinationEndPoint?.Address is { } a ? (a.IsIPv4MappedToIPv6 ? a.MapToIPv4() : a).ToString() : null;
                    via = ne?.LocalCandidate?.ToShortString() + " -> " + ne?.RemoteCandidate?.DestinationEndPoint;
                }
                catch { }
                owner._log.LogInformation("webrtc {ConnId} open via {Via}", connId, via);
                var info = new PhoneLinkInfo("webrtc", ip ?? Peer.Ip, Peer.UserAgent);
                _deliver.Writer.TryWrite(s => s.OnConnected(connId, info));
                if (early is not null) foreach (var m in early) _deliver.Writer.TryWrite(s => s.OnMessage(connId, m));
            }
            owner._byConn[connId] = this;
            _ = Task.Run(DeliverLoopAsync);
            _ = Task.Run(SendLoopAsync);
        }

        private void OnMessage(RTCDataChannel dc, DataChannelPayloadProtocols protocol, byte[] data)
        {
            if (data.Length > owner._opt.MaxMessageBytes || Volatile.Read(ref _torn) != 0) return;
            if (!MessageCodec.TryParse(data, out var msg)) return;
            if (msg.GetProperty("t").GetString() is { } t && t.StartsWith('_'))
            {
                // Transport control (PROTOCOL §5.4): keepalive/RTT probe from connection.js.
                if (t == "_ping" && _announced)
                    Enqueue(JsonSerializer.SerializeToUtf8Bytes(new { t = "_pong", n = msg.TryGetProperty("n", out var n) ? (object)n : null }, MessageCodec.SerializerOptions), reliable: dc.label != "in");
                return;
            }
            lock (_gate)
            {
                if (!_rate.Take()) { Drop("rate limited"); return; }
                if (!_announced) { if (_early is { Count: < 64 }) _early.Add(msg); return; }
                if (!_deliver.Writer.TryWrite(s => s.OnMessage(connId, msg)))
                {
                    if (dc.label == "in") { Drop("server busy"); return; } // input packets may be dropped
                    owner._log.LogWarning("webrtc {ConnId}: server not keeping up, closing", connId);
                    ThreadPool.QueueUserWorkItem(_ => Teardown("delivery queue full"));
                }
            }
        }

        private void Drop(string why)
        {
            if (_drops++ % 500 == 0) owner._log.LogInformation("webrtc {ConnId}: dropping messages ({Why})", connId, why);
        }

        private async Task DeliverLoopAsync()
        {
            await foreach (var action in _deliver.Reader.ReadAllAsync())
            {
                try { action(owner._sink.Sink); }
                catch (Exception ex) { owner._log.LogError(ex, "webrtc {ConnId}: sink threw", connId); }
            }
        }

        public void Enqueue(byte[] data, bool reliable)
        {
            if (!_out.Writer.TryWrite((data, reliable)) && reliable)
            {
                owner._log.LogWarning("webrtc {ConnId}: send queue full, closing", connId);
                Teardown("send queue full");
            }
        }

        private async Task SendLoopAsync()
        {
            try
            {
                await foreach (var (data, reliable) in _out.Reader.ReadAllAsync())
                {
                    var dc = (!reliable && _in is { readyState: RTCDataChannelState.open } u) ? u : _msg;
                    if (dc is null || dc.readyState != RTCDataChannelState.open) break;
                    if (!reliable && dc == _in && dc.bufferedAmount > 64 * 1024) continue; // stale input: drop
                    while (dc.bufferedAmount > 1024 * 1024 && Volatile.Read(ref _torn) == 0) await Task.Delay(10);
                    dc.send(Encoding.UTF8.GetString(data));
                }
            }
            catch (Exception ex) { owner._log.LogDebug(ex, "webrtc {ConnId} send failed", connId); }
            Teardown("send loop ended");
        }

        public void Teardown(string why)
        {
            if (Interlocked.Exchange(ref _torn, 1) != 0) return;
            _out.Writer.TryComplete();
            owner._byPc.TryRemove(new KeyValuePair<string, Session>(key, this));
            owner._byConn.TryRemove(new KeyValuePair<string, Session>(connId, this));
            owner._log.LogInformation("webrtc {ConnId} closed: {Why}", connId, why);
            try { pc.close(); } catch { }
            lock (_gate)
            {
                // Exactly one OnDisconnected after OnConnected, after every message already queued.
                if (Connected)
                {
                    var writer = _deliver.Writer;
                    // A full queue must still end with the disconnect: wait for room off this thread.
                    if (!writer.TryWrite(s => s.OnDisconnected(connId)))
                        _ = Task.Run(async () => { await writer.WriteAsync(s => s.OnDisconnected(connId)); writer.TryComplete(); });
                    else writer.TryComplete();
                }
                else _deliver.Writer.TryComplete();
            }
        }
    }
}
