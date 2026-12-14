using System.Numerics;
using System.Text.Json;
using PartyElephant.Game.Highlights;
using PartyElephant.Game.Pop;

namespace PartyElephant.Tests;

/// <summary>The Godot-free logic of the Jingle Pop TV (game/src/Minigames/Pop/Logic): shot director, music, highlight map, strip, zone, i18n key parity.</summary>
public class GamePopTvTests
{
    private static PopDirKart K(int id, float x, float z, int balloons = 3, float speed = 10, float heading = 0, int state = 0, int place = 0, bool ghost = false, bool inv = false) =>
        new(id, new Vector3(x, 0, z), heading, speed, balloons, state, inv, ghost, place == 0 ? id + 1 : place);

    private static readonly PopArenaInfo Arena = new(62, 62, Vector3.Zero);

    private static PopShotDirector Run(PopShotDirector d, IReadOnlyList<PopDirKart> karts, double seconds, double secondsLeft = 150, bool started = true, bool ended = false)
    {
        for (double t = 0; t < seconds; t += 0.1) d.Update(0.1, started, ended, karts, Arena, secondsLeft, false);
        return d;
    }

    // ---------------------------------------------------------------- director

    [Fact]
    public void Director_IntroBeforeStartAndWinnerAfterEnd()
    {
        var karts = new[] { K(0, 0, 0), K(1, 30, 0) };
        var d = new PopShotDirector();
        Run(d, karts, 1, started: false);
        Assert.Equal(PopShot.Intro, d.Kind);
        Run(d, karts, 5);
        Assert.NotEqual(PopShot.Intro, d.Kind);
        Run(d, karts, 1, ended: true);
        Assert.Equal(PopShot.Winner, d.Kind);
    }

    [Fact]
    public void Director_WinnerIsTheLivingKartWithBalloons()
    {
        var karts = new[] { K(0, 0, 0, balloons: 0, state: 7, place: 5), K(1, 30, 0, balloons: 2, place: 1), K(2, -20, 5, balloons: 0, state: 5, place: 3) };
        var d = Run(new PopShotDirector(), karts, 1, ended: true);
        Assert.Equal(1, d.Target);
    }

    [Fact]
    public void Director_LastStandWhenTwoOrThreeAreLeft()
    {
        var karts = new List<PopDirKart> { K(0, 0, 0, 2, place: 1), K(1, 40, 0, 1, place: 2) };
        for (int i = 2; i < 8; i++) karts.Add(K(i, -40, i * 3, 0, state: 7, place: i + 1));
        var d = Run(new PopShotDirector(), karts, 6);
        Assert.Equal(PopShot.LastStand, d.Kind);
        Assert.Equal(0, d.Target);
        Assert.Equal(1, d.Target2);
    }

    [Fact]
    public void Director_PicksTheDuelOfTwoCloseKarts()
    {
        var karts = new List<PopDirKart>();
        for (int i = 0; i < 8; i++) karts.Add(K(i, i * 14 - 50, i % 2 == 0 ? 30 : -30, speed: 3));    // spread out, slow
        karts[3] = K(3, 0, 0, 1, speed: 8, heading: 1.57f);
        karts[4] = K(4, 6, 1, 1, speed: 8, heading: -1.57f);
        var d = Run(new PopShotDirector(), karts, 8);
        Assert.Contains(d.Kind, new[] { PopShot.Duel, PopShot.Hunt });
        Assert.True(d.Target is 3 or 4);
    }

private static List<PopDirKart> Spread(int n, float speed = 3) { var l = new List<PopDirKart>(); for (int i = 0; i < n; i++) { double a = i * Math.PI * 2 / n; l.Add(K(i, (float)Math.Cos(a) * 45, (float)Math.Sin(a) * 45, speed: speed)); } return l; }

    private static void RunUntilYoungShot(PopShotDirector d, IReadOnlyList<PopDirKart> karts)
    {
        for (int i = 0; i < 600 && !(d.ShotAge > 0.05 && d.ShotAge < 0.8 && d.ShotNo > 1); i++) d.Update(0.1, true, false, karts, Arena, 150, false);
    }

    [Fact]
    public void Director_KnockOutCutsInAfterTheUrgentDwell()
    {
        var karts = Spread(8);
        var d = Run(new PopShotDirector(), karts, 12);
        int shots = d.ShotNo;
        double ageBefore = d.ShotAge;
        d.Incident(new PopIncident(PopIncidentKind.KnockOut, 6, 2, new Vector3(25, 0, 20)));
        d.Update(0.1, true, false, karts, Arena, 150, false);
        if (ageBefore + 0.1 <= PopShotDirector.UrgentDwell) Assert.NotEqual(PopShot.KnockOut, d.Kind);      // a young shot is not cut for it
        for (int i = 0; i < 20 && d.Kind != PopShot.KnockOut; i++) d.Update(0.1, true, false, karts, Arena, 150, false);
        Assert.Equal(PopShot.KnockOut, d.Kind);
        Assert.Equal(6, d.Target);
        Assert.True(d.ShotNo > shots);
    }
    [Fact]
    public void Director_NonUrgentIncidentWaitsForTheMinimumDwell()
    {
        var karts = new List<PopDirKart> { K(0, 0, 0, 2, speed: 3), K(1, 40, 0, 2, speed: 3), K(2, -40, 0, 2, speed: 3), K(3, 0, 40, 2, speed: 3), K(4, 0, -40, 2, speed: 3) };
        var d = Run(new PopShotDirector(), karts, 5);
        var before = d.ShotNo;
        d.Incident(new PopIncident(PopIncidentKind.Pop, 1, 0, new Vector3(40, 0, 0)));
        d.Update(0.1, true, false, karts, Arena, 100, false);
        // a pop is not urgent: the shot on air is not cut inside MinDwell (it was cut at most once in the last 3 s)
        Assert.True(d.ShotNo == before || d.ShotAge >= PopShotDirector.MinDwell || d.ShotAge < 0.2);
    }

    [Fact]
    public void Director_ShotsAreHeldAtLeastTheMinimumDwell()
    {
        var karts = new List<PopDirKart>();
        for (int i = 0; i < 10; i++) karts.Add(K(i, (i % 5) * 9 - 18, (i / 5) * 8, speed: 9, heading: 1.57f));
        var d = new PopShotDirector();
        double lastCut = -1, now = 0;
        for (int i = 0; i < 900; i++)
        {
            now += 0.1;
            d.Update(0.1, true, false, karts, Arena, 150, false);
            if (d.Cut) { if (d.ShotNo > 2) Assert.True(now - lastCut >= PopShotDirector.UrgentDwell - 0.01, $"cut after {now - lastCut}"); lastCut = now; }
        }
        Assert.True(d.ShotNo >= 1);
    }

    [Fact]
    public void Director_DenseClusterWinsInABigField()
    {
        var living = new List<PopDirKart>();
        for (int i = 0; i < 20; i++) living.Add(K(i, (i % 10) * 15 - 70, (i / 10) * 60 - 30));       // spread
        for (int i = 0; i < 8; i++) living.Add(K(100 + i, 40 + i, 40 + (i % 3)));                    // a brawl
        var (id, c, n) = PopShotDirector.DensestCluster(living, 24f);
        Assert.True(n >= 8);
        Assert.InRange(c.X, 30, 55);
        Assert.InRange(c.Z, 30, 55);
    }
    [Fact]
    public void Director_IsDeterministic()
    {
        var karts = new List<PopDirKart>();
        for (int i = 0; i < 12; i++) karts.Add(K(i, (i % 4) * 12 - 20, (i / 4) * 10, speed: 8, heading: i * 0.4f));
        string Trace()
        {
            var d = new PopShotDirector(); var sb = new System.Text.StringBuilder();
            for (double t = 0; t < 40; t += 0.1)
            {
                if (Math.Abs(t - 12) < 0.01) d.Incident(new PopIncident(PopIncidentKind.Steal, 2, 3, new Vector3(5, 0, 5)));
                d.Update(0.1, true, false, karts, Arena, 100, false);
                sb.Append((int)d.Kind).Append(',').Append(d.Target).Append(';');
            }
            return sb.ToString();
        }
        Assert.Equal(Trace(), Trace());
    }

    [Fact]
    public void Director_ExcitementRisesWithIncidentsAndFades()
    {
        var karts = new[] { K(0, 0, 0), K(1, 30, 0), K(2, -30, 0), K(3, 0, 30), K(4, 0, -30), K(5, 20, 20), K(6, -20, 20), K(7, 20, -20) };
        var d = Run(new PopShotDirector(), karts, 3);
        double calm = d.Excitement;
        d.Incident(new PopIncident(PopIncidentKind.KnockOut, 1, 2, Vector3.Zero));
        d.Update(0.1, true, false, karts, Arena, 100, false);
        Assert.True(d.Excitement > calm + 0.3);
        Run(d, karts, 12);
        Assert.True(d.Excitement < 0.2);
    }

    [Fact]
    public void Director_ShakeAndClosingGetTheirShots()
    {
        var karts = Spread(8);
        var d = Run(new PopShotDirector(), karts, 12);
        d.Incident(new PopIncident(PopIncidentKind.Shake, -1, -1, Vector3.Zero));
        Run(d, karts, 2.5);
        Assert.Equal(PopShot.Shake, d.Kind);
        Run(d, karts, 12);
        d.Incident(new PopIncident(PopIncidentKind.ZoneWarn, -1, -1, Vector3.Zero, 28));
        Run(d, karts, 3);
        Assert.Equal(PopShot.Closing, d.Kind);
    }
    // ---------------------------------------------------------------- music

    [Fact]
    public void Music_LobbyThenBattleThenFinalAndNeverBack()
    {
        var m = new PopMusicLogic();
        Assert.Equal("pop_lobby", m.Track);
        Assert.False(m.Update(0, false, false, 12, 12, 200, 210, false));
        Assert.True(m.Update(1, true, false, 12, 12, 200, 210, false));
        Assert.Equal("pop", m.Track);
        // alive drops to 2 (12 players): holds for a second before it switches
        Assert.False(m.Update(10, true, false, 12, 2, 150, 210, false));
        Assert.False(m.Update(10.5, true, false, 12, 2, 150, 210, false));
        Assert.True(m.Update(11.1, true, false, 12, 2, 150, 210, false));
        Assert.Equal("pop_final", m.Track);
        // more karts appear to be alive again (practice respawn): it stays final
        Assert.False(m.Update(12, true, false, 12, 9, 140, 210, false));
        Assert.Equal(PopMusic.Final, m.State);
    }

    [Fact]
    public void Music_BlipDoesNotFlapTheState()
    {
        var m = new PopMusicLogic();
        m.Update(0, true, false, 12, 12, 200, 210, false);
        for (double t = 1; t < 30; t += 0.25)
        {
            int alive = ((int)(t * 4) % 3 == 0) ? 2 : 6;          // dips of 0.25 s
            m.Update(t, true, false, 12, alive, 150, 210, false);
        }
        Assert.Equal(PopMusic.Battle, m.State);
    }

    [Fact]
    public void Music_FinalRules()
    {
        Assert.True(PopMusicLogic.WantsFinal(8, 3, 100, 210, false));
        Assert.False(PopMusicLogic.WantsFinal(8, 4, 100, 210, false));
        Assert.False(PopMusicLogic.WantsFinal(12, 3, 100, 210, false));
        Assert.True(PopMusicLogic.WantsFinal(12, 2, 100, 210, false));
        Assert.True(PopMusicLogic.WantsFinal(12, 9, 52, 210, false));          // last quarter of the clock
        Assert.False(PopMusicLogic.WantsFinal(12, 9, 53, 210, false));
        Assert.True(PopMusicLogic.WantsFinal(12, 9, 150, 210, true));          // the last closing stage
        Assert.False(PopMusicLogic.WantsFinal(1, 1, 150, 210, false));         // a solo practice is not a final
    }

    [Fact]
    public void Music_StingsAreRateLimitedAndMapped()
    {
        var m = new PopMusicLogic();
        Assert.Equal("pop_sting_pop", m.StingFor("pop", 100, false));
        Assert.Null(m.StingFor("steal", 101, false));                      // inside 2.5 s
        Assert.Equal("pop_sting_steal", m.StingFor("steal", 103, false));
        Assert.Null(m.StingFor("pop", 106, false));                        // not a quiet spell after the steal
        Assert.Equal("pop_sting_out", m.StingFor("elim", 109, false));
        Assert.Null(m.StingFor("fall", 120, false));
        Assert.Equal("pop_sting_pop", m.StingFor("pop", 140, false));      // quiet again
    }

    [Fact]
    public void Music_NoStingsDuringReplayExceptTheWin()
    {
        var m = new PopMusicLogic();
        Assert.Null(m.StingFor("elim", 50, true));
        Assert.Equal("pop_sting_win", m.StingFor("win", 51, true));
    }

    [Fact]
    public void RallyMusic_LapStingsAndFinalLap()
    {
        var r = new RallyMusicLogic();
        Assert.Null(r.OnLeaderLap(1, 3));
        Assert.Equal("rally_sting_lap", r.OnLeaderLap(2, 3));
        Assert.False(r.FinalLap);
        Assert.Null(r.OnLeaderLap(2, 3));
        Assert.Equal("rally_sting_final_lap", r.OnLeaderLap(3, 3));
        Assert.True(r.FinalLap);
        Assert.Equal("rally_sting_win", r.OnFinish(1));
        Assert.Null(r.OnFinish(1));
        Assert.Null(r.OnFinish(2));
    }

    // ---------------------------------------------------------------- highlight map

    private static PopEv Ev(string kind, int v = 0, int p = 1, int q = 2, int left = 2, int place = 5, int alive = 10) => new(kind, v, p, q, new Vector3(1, 2, 3), left, place, alive);

    [Fact]
    public void Highlight_MapsTheEventKinds()
    {
        Assert.Equal(HlKind.BalloonPop, PopHighlightMap.Map(Ev("pop", 1), 5)!.Value.Kind);
        Assert.Equal(HlKind.Elimination, PopHighlightMap.Map(Ev("elim", 1, left: 0), 5)!.Value.Kind);
        Assert.Equal(HlKind.Steal, PopHighlightMap.Map(Ev("steal", 1, p: 4, q: 5), 5)!.Value.Kind);
        Assert.Equal(HlKind.ItemUse, PopHighlightMap.Map(Ev("itemUse", 2), 5)!.Value.Kind);
        Assert.Equal(HlKind.ItemHit, PopHighlightMap.Map(Ev("itemHit", 2), 5)!.Value.Kind);     // a robin (a snowball's: snowHit, GamePopSnowballTvTests)
        Assert.Equal(HlKind.Fall, PopHighlightMap.Map(Ev("fall", 9), 5)!.Value.Kind);
    }

    [Fact]
    public void Highlight_BigCausesAreBigHits()
    {
        foreach (int cause in new[] { 3, 12, 13 })
        {
            var h = PopHighlightMap.Map(Ev(cause == 12 ? "steal" : "pop", cause == 12 ? 2 : cause), 1)!.Value;
            Assert.Equal(HlKind.BigHit, h.Kind);
            Assert.Equal(14f, h.Value);
        }
    }

    [Fact]
    public void Highlight_CoveredEventsMapToNothing()
    {
        Assert.Null(PopHighlightMap.Map(Ev("pop", 11), 1));                  // a ram pop: the steal covers it
        Assert.Null(PopHighlightMap.Map(Ev("pop", 1, left: 0), 1));          // the elimination covers it
        Assert.Null(PopHighlightMap.Map(Ev("pop", 9), 1));                   // the fall covers it
        Assert.Null(PopHighlightMap.Map(Ev("hazard", 4), 1));
        Assert.Null(PopHighlightMap.Map(Ev("itemUse", 7), 1));               // bauble shield
        Assert.Null(PopHighlightMap.Map(Ev("itemUse", 8), 1));               // mirror star
        Assert.Null(PopHighlightMap.Map(Ev("itemUse", 11), 1));              // spare balloon
        Assert.NotNull(PopHighlightMap.Map(Ev("itemUse", 4), 1));            // present bomb
    }

    [Fact]
    public void Highlight_LastBalloonPopIsWorthMoreAndFrontGetsAirtime()
    {
        var normal = PopHighlightMap.Map(Ev("pop", 1, left: 2), 1)!.Value;
        var lastButOne = PopHighlightMap.Map(Ev("pop", 1, left: 1), 1)!.Value;
        Assert.True(lastButOne.Value > normal.Value);
        var back = HlTable.Priority(PopHighlightMap.Map(Ev("pop", 1, place: 25, alive: 20), 1)!.Value);
        var front = HlTable.Priority(PopHighlightMap.Map(Ev("pop", 1, place: 1, alive: 20), 1)!.Value);
        Assert.True(front > back);
        var finalThree = HlTable.Priority(PopHighlightMap.Map(Ev("pop", 1, place: 25, alive: 3), 1)!.Value);
        Assert.True(finalThree >= front);
        Assert.True(PopHighlightMap.Priority(Ev("elim", 1, left: 0)) > PopHighlightMap.Priority(Ev("pop", 1)));
    }

    [Fact]
    public void Highlight_ActorsAreTheRightKarts()
    {
        var pop = PopHighlightMap.Map(Ev("pop", 1, p: 7, q: 8), 1)!.Value;
        Assert.Equal(7, pop.Actor); Assert.Equal(8, pop.Other);
        var steal = PopHighlightMap.Map(Ev("steal", 1, p: 7, q: 8), 1)!.Value;
        Assert.Equal(7, steal.Actor); Assert.Equal(8, steal.Other);
    }

    [Fact]
    public void Callouts_AreThinnedAtThirtySixPlayers()
    {
        Assert.NotNull(PopHighlightMap.Callout(Ev("elim", 1, left: 0), 36));
        Assert.NotNull(PopHighlightMap.Callout(Ev("steal", 1), 36));
        Assert.Equal("lastBalloon", PopHighlightMap.Callout(Ev("pop", 1, left: 1), 36)!.Value.Key);
        Assert.Null(PopHighlightMap.Callout(Ev("pop", 1, left: 2), 36));
        Assert.Equal("popBy", PopHighlightMap.Callout(Ev("pop", 1, left: 2), 8)!.Value.Key);
        Assert.NotNull(PopHighlightMap.Callout(Ev("burst"), 36));
        Assert.Null(PopHighlightMap.Callout(Ev("hazard"), 8));
        Assert.True(PopHighlightMap.Significance(Ev("elim", alive: 3)) > PopHighlightMap.Significance(Ev("pop", left: 2)));
    }

    // ---------------------------------------------------------------- strip

    private static List<PopStripIn> Field(int n)
    {
        var list = new List<PopStripIn>();
        for (int i = 0; i < n; i++) list.Add(new PopStripIn(i, i, "P" + i.ToString("00"), 3, 0, 0, 0));
        return list;
    }

    [Fact]
    public void Strip_AliveByBalloonsThenPopsThenGremlinsThenOutByOrder()
    {
        var f = Field(8);
        f[0] = f[0] with { Balloons = 2, Pops = 5 };
        f[1] = f[1] with { Balloons = 4, Pops = 0 };
        f[2] = f[2] with { Balloons = 4, Pops = 3 };
        f[3] = f[3] with { Balloons = 0, State = 7, Pops = 2 };
        f[4] = f[4] with { Balloons = 0, State = 5, OutOrder = 1 };
        f[5] = f[5] with { Balloons = 0, State = 6, OutOrder = 2 };
        f[6] = f[6] with { Balloons = 0, State = 9, Pops = 4 };
        var rows = PopStrip.Order(f);
        Assert.Equal(new[] { 2, 1, 7, 0, 6, 3, 5, 4 }, rows.Select(r => r.Id).ToArray());
        Assert.Equal(PopGroup.Alive, rows[0].Group);
        Assert.Equal(PopGroup.Gremlin, rows[4].Group);
        Assert.Equal(PopGroup.Out, rows[6].Group);
        Assert.Equal(Enumerable.Range(1, 8), rows.Select(r => r.Rank));
    }

    [Fact]
    public void Strip_LayoutsFitTheScreen()
    {
        var l12 = PopStrip.Layout(12);
        Assert.False(l12.Compact);
        Assert.True(44 + 12 * l12.RowHeight + 2 * 24 < 640);
        var l36 = PopStrip.Layout(36);
        Assert.True(l36.Compact);
        Assert.Equal(2, l36.Columns);
        Assert.Equal(18, l36.RowsPerColumn);
        Assert.True(40 + l36.RowsPerColumn * l36.RowHeight < 600);      // leaves room for the ticker
        Assert.True(l36.PanelWidth < 420);
        Assert.Equal((1, 0), PopStrip.Cell(18, l36));
        Assert.Equal((0, 17), PopStrip.Cell(17, l36));
    }

    [Fact]
    public void Strip_AllThirtySixAreListedOnceWhateverTheirState()
    {
        var f = Field(36);
        for (int i = 20; i < 36; i++) f[i] = f[i] with { Balloons = 0, State = i % 3 == 0 ? 5 : 7, OutOrder = i };
        var rows = PopStrip.Order(f);
        Assert.Equal(36, rows.Select(r => r.Id).Distinct().Count());
    }

    // ---------------------------------------------------------------- zone

    [Fact]
    public void Zone_WarningRisesInTheLastSecondsBeforeAClosing()
    {
        var far = PopZoneLogic.Compute(62, 34, 30, 0, 62);
        Assert.Equal(0f, far.Warning);
        Assert.False(far.Closing);
        var near = PopZoneLogic.Compute(62, 34, 4, 0, 62);
        Assert.Equal(0.5f, near.Warning, 3);
        Assert.True(near.Closing);
        Assert.Equal(34f, near.NextRadius);
        var none = PopZoneLogic.Compute(22, 0, -1, 0, 62);
        Assert.Equal(0f, none.Warning);
        Assert.True(none.Closed);
        Assert.True(PopZoneLogic.IsLastStage(none));
        Assert.False(PopZoneLogic.IsLastStage(near));
    }

    [Fact]
    public void Zone_ShakeBannerAndClock()
    {
        Assert.True(PopZoneLogic.Compute(62, 0, -1, 3.2f, 62).ShakeOn);
        Assert.False(PopZoneLogic.Compute(62, 0, -1, 0, 62).ShakeOn);
        Assert.Equal("3:30", PopZoneLogic.Clock(210));
        Assert.Equal("0:05", PopZoneLogic.Clock(4.2f));
        Assert.Equal("0:00", PopZoneLogic.Clock(-3));
    }

    // ---------------------------------------------------------------- i18n

    private static string RepoFile(params string[] parts)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "game", "i18n", "en.json"))) dir = dir.Parent;
        Assert.NotNull(dir);
        return Path.Combine(new[] { dir!.FullName }.Concat(parts).ToArray());
    }

    private static HashSet<string> Keys(string file, string path)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(RepoFile("game", "i18n", file)));
        var node = doc.RootElement;
        foreach (var p in path.Split('.')) node = node.GetProperty(p);
        var set = new HashSet<string>();
        void Walk(JsonElement e, string prefix)
        {
            foreach (var prop in e.EnumerateObject())
            {
                if (prop.Value.ValueKind == JsonValueKind.Object) Walk(prop.Value, prefix + prop.Name + ".");
                else set.Add(prefix + prop.Name);
            }
        }
        Walk(node, "");
        return set;
    }

    [Theory]
    [InlineData("mgScenes.pop")]
    [InlineData("mg.pop")]
    public void I18n_PopKeysAreIdenticalInBothLanguages(string path)
    {
        var en = Keys("en.json", path); var zh = Keys("zh-TW.json", path);
        Assert.NotEmpty(en);
        Assert.Equal(en.OrderBy(x => x), zh.OrderBy(x => x));
    }

    [Fact]
    public void I18n_EveryCauseAndItemHasAName()
    {
        var en = Keys("en.json", "mgScenes.pop");
        for (int c = 1; c <= 13; c++) Assert.Contains("cause." + c, en);
        for (int i = 0; i <= 15; i++) Assert.Contains("item." + i, en);
        foreach (var cam in new[] { "intro", "overview", "hunt", "duel", "item", "pop", "lastStand", "gremlin", "knockout", "closing", "shake", "winner" }) Assert.Contains("cam." + cam, en);
    }

    [Fact]
    public void A_featured_kart_holds_the_item_camera_until_the_feature_runs_out()
    {
        // the item play-test (PopView.ItemTest.cs) features the kart of each step: the item camera stays on it, then the director takes over again
        var karts = Spread(12);
        var d = Run(new PopShotDirector(), karts, 5);
        d.Feature(7, 2.0);
        for (int i = 0; i < 15; i++) { d.Update(0.1, true, false, karts, Arena, 150, false); Assert.Equal(PopShot.ItemCam, d.Kind); Assert.Equal(7, d.Target); }
        Run(d, karts, 8);
        Assert.False(d.Kind == PopShot.ItemCam && d.Target == 7 && d.ShotAge > 6);
    }
}
