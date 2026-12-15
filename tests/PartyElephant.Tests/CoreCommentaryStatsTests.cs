using PartyElephant.Core.Broadcast;

namespace PartyElephant.Tests;

public class CoreCommentaryStatsTests
{
    [Fact]
    public void Stats_count_speech_silence_kinds_and_hosts()
    {
        var s = new CommentaryStats();
        s.Begin("rally", 10);
        s.Line(12, 3, HostSeat.PlayByPlay, LineKind.Call);          // 12-15
        s.Line(16, 4, HostSeat.Colour, LineKind.Banter);            // 16-20
        s.Line(19, 2, HostSeat.PlayByPlay, LineKind.Reaction);      // 19-21 overlaps the banter by 1 s
        s.Line(40, 5, HostSeat.Colour, LineKind.Moment);            // 40-45
        s.Event("offered", 30);
        s.Event("called");
        s.End(50);
        var r = s.Summarize(99);
        Assert.Equal(40, r.Elapsed, 3);
        Assert.Equal(3 + 5 + 5, r.Speech, 3);                       // the overlap counts once
        Assert.Equal(1 - 13 / 40.0, r.SilenceShare, 3);
        Assert.Equal(19, r.LongestSilence, 3);                      // 21 to 40
        Assert.Equal(2, r.CannedLines);
        Assert.Equal(5, r.CannedSeconds, 3);
        Assert.Equal(1, r.BanterLines);
        Assert.Equal(1, r.MomentLines);
        Assert.Equal(2, r.PbpLines);
        Assert.Equal(5, r.PbpSeconds, 3);
        Assert.Equal(9, r.ColSeconds, 3);
        Assert.Equal(4 / 7.0, r.SecondsImbalance, 3);
        Assert.Equal(0, r.LinesImbalance, 3);
        string line = s.Format(99);
        Assert.Contains("rally: 40.0 s", line);
        Assert.Contains("offered=30", line);
        Assert.Contains("called=1", line);
    }

    [Fact]
    public void A_silent_stretch_is_all_silence()
    {
        var s = new CommentaryStats();
        s.Begin("pop", 0);
        var r = s.Summarize(30);
        Assert.Equal(1, r.SilenceShare, 3);
        Assert.Equal(30, r.LongestSilence, 3);
        Assert.Equal(0, r.SecondsImbalance);
    }
}
