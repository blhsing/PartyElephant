using System.Text.Json;
using PartyElephant.Core;
using PartyElephant.Core.Minigames;
using PartyElephant.Online.Auth;
using PartyElephant.Online.Hosting;
using PartyElephant.Online.Hosts;

namespace PartyElephant.Online.Tests;

/// <summary>Records the calls the bridge makes.</summary>
public sealed class FakeHosts : IOnlineHosts
{
    public readonly List<string> Calls = [];
    public event Action<HostsSay>? Say;
    public HostsSettings Settings { get; private set; } = new();
    public void Raise(HostsSay s) => Say?.Invoke(s);
    public void Configure(HostsSettings settings) { Settings = settings; Calls.Add($"configure {settings.VoiceEnabled} {settings.WriterEnabled}"); }
    public void Roster(IReadOnlyList<HostsPlayer> players, double now) => Calls.Add($"roster {players.Count} fillers={players.Count(p => p.Filler)} keys={string.Join(",", players.Where(p => !p.IsBot).Select(p => p.PlayerKey))}");
    public void Phase(HostsPhase phase, double now, string? gameId = null) => Calls.Add($"phase {phase} {gameId}");
    public void RoundStarted(string gameId, double now) => Calls.Add($"start {gameId}");
    public void Frame(string gameId, int tick, IReadOnlyList<FrameEvent> events, double now) => Calls.Add($"frame {gameId}");
    public void RoundFinished(HostsRound round, double now) => Calls.Add($"round {round.GameId} {round.Round} {round.Placements.Count} {round.Standings.Count}");
    public void RotationFinished(IReadOnlyList<HostsStanding> ranking, double now) => Calls.Add($"rotation {ranking.Count}");
    public void Tick(double now) { }
    public ClipRef? TryGetClip(string clipId) => null;
    public HostsHealth Health() => new(true, false, ["zh-TW"], "ok", true, 0, 0, 0, 0, 0, "off", 0, 0);
    public Task<bool> CheckSpeechAsync(CancellationToken ct) => Task.FromResult(true);
    public void Dispose() { }
}

public class HostsBridgeTests
{
    [Fact]
    public void The_loop_feeds_the_hosts_and_their_lines_reach_phones()
    {
        var fake = new FakeHosts();
        var (host, _, _) = HostFactory.Create("""{"minPlayers": 3, "minigames": ["trapdoor"], "practiceCapSeconds": 0, "writerEnabled": true}""",
            bridge: new OnlineHostsBridge(fake));
        Assert.Contains("configure True True", fake.Calls);

        var link = new RecordingLink();
        var conn = host.Connect(link, new OnlineConnInfo(OnlineRole.Phone, "127.0.0.1", "test", new TmcIdentity("100001", "王小明")))!;
        host.OnMessage(conn, JsonDocument.Parse("""{"t":"hello","playerKey":"x","avatarId":"elf_01","lang":"zh-TW"}""").RootElement);
        for (int i = 0; i < 400 && host.Session.State.Rounds.Count == 0; i++) host.Step(60);
        host.Step(10);

        Assert.Contains(fake.Calls, c => c.StartsWith("roster") && c.Contains("tmc:100001") && c.Contains("fillers=2"));
        Assert.Contains("phase Countdown trapdoor", fake.Calls);
        Assert.Contains("start trapdoor", fake.Calls);
        Assert.Contains("phase Playing trapdoor", fake.Calls);
        Assert.Contains(fake.Calls, c => c.StartsWith("round trapdoor 1 3"));
        Assert.Contains("phase Results trapdoor", fake.Calls);

        fake.Raise(new HostsSay("zh-TW", "pbp", "abc", "開始了！", 1200, Cut: true, Name: "熱血少年"));
        fake.Raise(new HostsSay("en", "pbp", "def", "Here we go!", 1000));
        host.Step(1);
        var say = Assert.Single(link.OfType("say"));
        Assert.Equal("開始了！", say.GetProperty("text").GetString());
        Assert.True(say.GetProperty("cut").GetBoolean());
        Assert.Equal("zh-TW", say.GetProperty("lang").GetString());
        Assert.Equal("熱血少年", say.GetProperty("name").GetString());   // the host's display name, for the TV view's caption chip
    }

    [Fact]
    public void A_listener_in_a_language_without_hosts_hears_the_configured_one()
    {
        // the live bug: hostLanguages defaults to zh-TW only, and English phones and browsers heard nothing
        var fake = new FakeHosts();
        var (host, _, _) = HostFactory.Create("""{"minPlayers": 3, "minigames": ["trapdoor"], "practiceCapSeconds": 0}""", bridge: new OnlineHostsBridge(fake));
        var phone = new RecordingLink();
        var conn = host.Connect(phone, new OnlineConnInfo(OnlineRole.Phone, "127.0.0.1", "test", new TmcIdentity("100001", "王小明")))!;
        host.OnMessage(conn, JsonDocument.Parse("""{"t":"hello","playerKey":"x","avatarId":"elf_01","lang":"en"}""").RootElement);
        var tv = new RecordingLink();
        host.Connect(tv, new OnlineConnInfo(OnlineRole.Tv, "127.0.0.1", "tv", Lang: "en"));
        host.Step(1);
        Assert.Equal("zh-TW", host.HostsLanguageFor("en"));
        Assert.Equal("zh-TW", host.HostsLanguageFor(null));

        fake.Raise(new HostsSay("zh-TW", "pbp", "abc", "開始了！", 1200));
        host.Step(1);
        Assert.Equal("開始了！", Assert.Single(phone.OfType("say")).GetProperty("text").GetString());
        Assert.Equal("開始了！", Assert.Single(tv.OfType("say")).GetProperty("text").GetString());
    }

    [Fact]
    public void Frame_events_are_read_from_any_sim_frame()
    {
        var ev = new FrameEvent(5, "fall", 2, 1f);
        var frame = new BumperFrame(5, 1f, 30f, [], [ev]);
        Assert.Equal([ev], OnlineHostsBridge.EventsOf(frame));
        Assert.Empty(OnlineHostsBridge.EventsOf(new { X = 1 }));
        Assert.Empty(OnlineHostsBridge.EventsOf(null));
    }
}

public class TvFeedTests
{
    [Fact]
    public void Landscape_games_send_one_shared_spectator_view()
    {
        PartyElephant.Core.Minigames.GlideAcademy.PhoneViewEnabled = true;
        PartyElephant.Core.Minigames.TrapdoorTwirl.DefaultPhoneViews = true;
        PartyElephant.Core.Minigames.BumperBash.DefaultPhoneViews = true;
        var (host, _, _) = HostFactory.Create("""{"minPlayers": 4, "minigames": ["glide", "trapdoor", "bumper"], "practiceCapSeconds": 0}""");
        var tv = new RecordingLink();
        host.Connect(tv, new OnlineConnInfo(OnlineRole.Tv, "127.0.0.1", "tv"));
        var phone = new RecordingLink();
        var conn = host.Connect(phone, new OnlineConnInfo(OnlineRole.Phone, "127.0.0.1", "test", new TmcIdentity("100001", "王小明")))!;
        host.OnMessage(conn, JsonDocument.Parse("""{"t":"hello","playerKey":"x","avatarId":"elf_01","lang":"en"}""").RootElement);

        var seen = new Dictionary<string, JsonElement>();
        for (int i = 0; i < 300 && seen.Count < 3; i++)
        {
            host.Step(30);
            foreach (var m in tv.Messages.Where(m => m.GetProperty("t").GetString() == "tv" && m.GetProperty("kind").GetString() == "views"))
                seen.TryAdd(m.GetProperty("game").GetString()!, m);
            tv.Sent.Clear();
            if (host.Session.Phase == Phase.Playing && host.Session.State.Order[host.Session.State.RoundIndex] is var g && seen.ContainsKey(g)) host.Session.Skip();
        }
        Assert.Equal(["bumper", "glide", "trapdoor"], seen.Keys.Order().ToArray());
        foreach (var (game, m) in seen)
        {
            var v = Assert.Single(m.GetProperty("views").EnumerateArray());
            Assert.Equal(-1, v.GetProperty("id").GetInt32());
            Assert.Equal("view", v.GetProperty("t").GetString());
            Assert.True(v.EnumerateObject().Count() > 3, game + " view has its scene");
        }
        // the phones of these games get their own view stream too
        Assert.Contains(phone.Messages, m => m.GetProperty("t").GetString() == "view");
    }
}
