using System;
using System.IO;
using System.Net.Http;
using PartyElephant.Core;
using PartyElephant.Core.Broadcast;

namespace PartyElephant.Game.Commentary;

/// <summary>
/// The TV game's own model endpoint settings (plan 4.11): <c>endpoints.json</c> in the data folder (next to settings.json),
/// keys encrypted with DPAPI for the current Windows user. The writer runs in this process, so the file is read and written
/// here, not by the server. Nothing in here is ever logged except slot names and counts.
/// </summary>
public static class EndpointService
{
    private static EndpointStore? _store;
    private static string? _dir;

    private static ResearchService? _research;
    private static string? _researchDir;

    /// <summary>
    /// The research sheet of layer C (plan 4.7 item 5): its cache <c>research.json</c> sits in the data folder beside
    /// <c>endpoints.json</c>. Nothing in it names a player or the group.
    /// </summary>
    public static ResearchService Research
    {
        get
        {
            string dir = System.IO.Path.GetDirectoryName(Store.Path)!;
            if (_research is null || _researchDir != dir)
            {
                _researchDir = dir;
                _research = new ResearchService(Path.Combine(dir, "research.json"));
            }
            return _research;
        }
    }

    /// <summary>One HttpClient for every model call (time-outs are per call).</summary>
    public static readonly HttpClient Http = new() { Timeout = System.Threading.Timeout.InfiniteTimeSpan };

    public static EndpointStore Store
    {
        get
        {
            string dir = GameClient.Instance?.Hello?.DataDir is { Length: > 0 } d
                ? d : Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData), "PartyElephant");
            if (_store is null || _dir != dir)
            {
                _dir = dir;
                _store = new EndpointStore(Path.Combine(dir, "endpoints.json"), new DpapiKeyProtector());
                Log.Info("broadcast", $"endpoint settings {_store.Path}; banter slot {_store.Config.BanterWriter() ?? "none"}");
            }
            return _store;
        }
    }

    /// <summary>
    /// The GPU server's address lives in the settings (<c>broadcastUrl</c>, as before); the slot adopts it once, switched on,
    /// so a game that already talked to a server keeps doing so. After that the slot decides (off = no server).
    /// </summary>
    public static void AdoptSettings(GameSettings st)
    {
        var gpu = Store.Config.Gpu;
        if (gpu.Address is null && !string.IsNullOrWhiteSpace(st.BroadcastUrl))
            Store.Update(c => c with { Gpu = c.Gpu with { Address = st.BroadcastUrl, Enabled = true } });
    }

    /// <summary>The address to give the speech client: the settings address while the GPU slot is on, else none.</summary>
    public static string? SpeechUrl(GameSettings st) => Store.Config.Gpu.Enabled ? st.BroadcastUrl : null;

    /// <summary>Sets the GPU server address in both places (slot and settings).</summary>
    public static void SetGpuAddress(string? url)
    {
        url = string.IsNullOrWhiteSpace(url) ? null : url.Trim();
        Store.Update(c => c with { Gpu = c.Gpu with { Address = url, Enabled = url is not null || c.Gpu.Enabled } });
        _ = GameClient.Instance.ChangeSettings(x => x with { BroadcastUrl = url });
    }

    /// <summary>True when something that can speak or write is set up: the party-setup step makes sense then.</summary>
    public static bool Configured(GameSettings st) =>
        SpeechUrl(st) is not null || Store.Config.BanterWriter() is not null;
}
