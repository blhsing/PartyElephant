using System.Text.Json;
using PartyElephant.Game.AudioLogic;

namespace PartyElephant.Tests;

/// <summary>The music intensity switch (cross-fade to the "final" variant of Jingle Pop / Jingle Rally) and the shipped music list.</summary>
public class GameMusicSwitchTests
{
    private static string AudioDir()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
        {
            string p = Path.Combine(d.FullName, "game", "assets", "audio");
            if (Directory.Exists(p)) return p;
        }
        throw new DirectoryNotFoundException("game/assets/audio");
    }

    // ---- cross-fade curve ----

    [Fact]
    public void Crossfade_starts_on_the_old_music_and_ends_on_the_new()
    {
        var x = new MusicCrossfade(1.0, -3f, -1f);
        Assert.Equal(-3f, x.OutDb, 3);
        Assert.Equal(MusicCrossfade.SilenceDb, x.InDb);
        x.Advance(10);
        Assert.True(x.Done);
        Assert.Equal(MusicCrossfade.SilenceDb, x.OutDb);
        Assert.Equal(-1f, x.InDb, 3);
    }

    [Fact]
    public void Crossfade_keeps_the_summed_power_constant_and_is_monotonic()
    {
        var x = new MusicCrossfade(2.0, 0f, 0f);
        double prevOut = 2, prevIn = -1;
        for (int i = 0; i <= 200; i++)
        {
            var (o, n) = x.Gains();
            Assert.InRange(o * o + n * n, 0.9999, 1.0001);
            Assert.True(o <= prevOut + 1e-9 && n >= prevIn - 1e-9);
            (prevOut, prevIn) = (o, n);
            x.Advance(0.01);
        }
        Assert.True(x.Done);
    }

    [Fact]
    public void Crossfade_midpoint_is_minus_3_dB_on_both_sides_not_a_dip()
    {
        var x = new MusicCrossfade(1.0, 0f, 0f);
        x.Advance(0.5);
        Assert.Equal(-3.01f, x.OutDb, 1);
        Assert.Equal(-3.01f, x.InDb, 1);
    }

    [Fact]
    public void Crossfade_applies_the_base_level_of_each_track()
    {
        var x = new MusicCrossfade(1.0, -4f, 2f);
        x.Advance(0.5);
        Assert.Equal(-4f - 3.01f, x.OutDb, 1);
        Assert.Equal(2f - 3.01f, x.InDb, 1);
    }

    [Fact]
    public void Crossfade_with_zero_length_is_done_at_once()
    {
        var x = new MusicCrossfade(0, 0f, 0f);
        Assert.True(x.Done);
        Assert.Equal(MusicCrossfade.SilenceDb, x.OutDb);
        Assert.Equal(0f, x.InDb);
    }

    // ---- position mapping ----

    [Theory]
    [InlineData(10.0, 1.0, 1.1, 10.0 / 1.1)]
    [InlineData(33.0, 1.0, 1.1, 30.0)]
    [InlineData(11.0, 1.1, 1.0, 12.1)]
    [InlineData(5.0, 1.0, 1.0, 5.0)]
    public void Position_keeps_the_musical_time(double pos, double from, double to, double expected)
        => Assert.Equal(expected, MusicVariants.MapPosition(pos, from, to, 200, 4, true), 6);

    [Fact]
    public void Position_wraps_into_the_loop_when_the_target_is_shorter()
    {
        // base loop file: 100 s, loop from 20 s; the faster variant is 100/1.1 = 90.909 s with its loop from 18.18 s
        double len = 100 / 1.1, off = 20 / 1.1;
        for (double pos = 0; pos < 100; pos += 3.7)
        {
            double p = MusicVariants.MapPosition(pos, 1.0, 1.1, len, off, true);
            Assert.InRange(p, 0, len);
        }
        // a position inside the intro maps one to one, one past the end lands inside the loop
        Assert.Equal(5 / 1.1, MusicVariants.MapPosition(5, 1.0, 1.1, len, off, true), 6);
        Assert.True(MusicVariants.MapPosition(99.9, 1.0, 0.5, 60, 10, true) >= 10);
    }

    [Fact]
    public void Position_does_not_run_past_the_end_of_a_one_shot()
        => Assert.True(MusicVariants.MapPosition(50, 1.0, 1.0, 10, 0, false) < 10);

    [Fact]
    public void Position_is_safe_for_bad_input()
    {
        Assert.Equal(0, MusicVariants.MapPosition(-5, 1, 1, 10, 0, true));
        Assert.Equal(0, MusicVariants.MapPosition(5, 0, 0, 0, 0, true));
        Assert.InRange(MusicVariants.MapPosition(5, 0, 0, 10, 0, true), 0, 10);
    }

    [Fact]
    public void Final_ids_round_trip()
    {
        Assert.Equal("rally_final", MusicVariants.FinalOf("rally"));
        Assert.Equal("rally_final", MusicVariants.FinalOf("rally_final"));
        Assert.Equal("pop", MusicVariants.BaseOf("pop_final"));
        Assert.Equal("pop", MusicVariants.BaseOf("pop"));
    }

    // ---- the shipped list ----

    private static JsonElement Music() => JsonDocument.Parse(File.ReadAllText(Path.Combine(AudioDir(), "manifest.json"))).RootElement.GetProperty("music");

    [Theory]
    [InlineData("pop")]
    [InlineData("rally")]
    public void Final_variant_of_each_game_is_the_same_piece_sped_up(string id)
    {
        var m = Music();
        var b = m.GetProperty(id);
        var f = m.GetProperty(id + "_final");
        Assert.Equal(id, f.GetProperty("variant_of").GetString());
        double speed = f.GetProperty("speed").GetDouble();
        Assert.InRange(speed, 1.08, 1.12);
        // the file is the base file played faster: length and loop offset scale by 1/speed (to the sample, plus the encoder's frame)
        Assert.InRange(f.GetProperty("duration").GetDouble() * speed, b.GetProperty("duration").GetDouble() - 0.05, b.GetProperty("duration").GetDouble() + 0.05);
        Assert.InRange(f.GetProperty("loop_offset").GetDouble() * speed, b.GetProperty("loop_offset").GetDouble() - 0.05, b.GetProperty("loop_offset").GetDouble() + 0.05);
        Assert.True(b.GetProperty("loop").GetBoolean() && f.GetProperty("loop").GetBoolean());
    }

    [Fact]
    public void Every_pop_and_rally_music_file_exists_and_loops_are_marked()
    {
        var m = Music();
        string[] loops = ["pop_lobby", "pop", "pop_final", "rally_grid", "rally", "rally_final"];
        string[] stings = ["pop_sting_pop", "pop_sting_steal", "pop_sting_out", "pop_sting_win", "rally_sting_lap", "rally_sting_final_lap", "rally_sting_photo", "rally_sting_win"];
        foreach (var id in loops.Concat(stings))
        {
            var e = m.GetProperty(id);
            Assert.True(File.Exists(Path.Combine(AudioDir(), e.GetProperty("file").GetString()!.Replace('/', Path.DirectorySeparatorChar))), "missing file of " + id);
            Assert.Equal(loops.Contains(id), e.GetProperty("loop").GetBoolean());
        }
        foreach (var id in loops) Assert.InRange(m.GetProperty(id).GetProperty("duration").GetDouble(), 30, 200);
        foreach (var id in stings) Assert.InRange(m.GetProperty(id).GetProperty("duration").GetDouble(), 1, 6);
    }
}
