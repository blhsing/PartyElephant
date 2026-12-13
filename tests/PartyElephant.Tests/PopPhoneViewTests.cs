using PartyElephant.Core;
using PartyElephant.Core.Contracts;
using PartyElephant.Core.Minigames;
using Xunit;

namespace PartyElephant.Tests;

/// <summary>The Jingle Pop phone view carries the arena state the phone cannot predict (docs/PROTOCOL.md "Jingle Pop"): broken ice plates, smashed solids, shut gates, item boxes down.</summary>
public class PopPhoneViewTests
{
    private sealed class Rig
    {
        public readonly JinglePop G;
        public readonly List<MinigamePlayer> Players;
        private readonly Dictionary<int, PlayerInput> _in = new();
        public Rig(int n)
        {
            G = new JinglePop { Options = new PopOptions { StartGraceSeconds = 0 } };
            Players = MinigameSimTests.MakePlayers(n);
            G.Start(Players, 5, false);
            for (int i = 0; i < n; i++) { G.DebugGhost(Id(i), 0); G.DebugPlace(Id(i), -20f + 4f * i, 20f, 0f); }
        }
        public int Id(int i) => Players[i].PlayerId;
        public void Tick(int n = 1) { for (int t = 0; t < n; t++) G.Tick(_in); }
        public PopView View(int i, bool full = false) => (PopView)G.PhoneView(Id(i), full)!;
    }

    [Fact]
    public void Full_messages_carry_the_seed_and_the_player_count_and_the_others_do_not()
    {
        var r = new Rig(12);
        var full = r.View(0, true); var part = r.View(0);
        Assert.Equal(12, full.Pc); Assert.NotNull(full.Sd); Assert.Equal("snow-globe", full.Arena);
        Assert.Null(part.Pc); Assert.Null(part.Sd); Assert.Null(part.Arena);
        Assert.Equal(0, full.Me.Gc);
    }

    [Fact]
    public void A_quiet_arena_sends_none_of_the_state_lists()
    {
        var r = new Rig(3);
        r.Tick(5);
        var v = r.View(0);
        Assert.Null(v.Bd); Assert.Null(v.Br); Assert.Null(v.Sg); Assert.Null(v.Gs);
        var json = CoreJson.Serialize(v);
        Assert.DoesNotContain("\"bd\"", json); Assert.DoesNotContain("\"gs\"", json); Assert.DoesNotContain("\"sg\"", json); Assert.DoesNotContain("\"br\"", json);
    }

    [Fact]
    public void A_picked_up_item_box_is_down_in_the_bit_words_and_comes_back()
    {
        var r = new Rig(3);
        var m = r.G.Model;
        int b = Math.Min(2, m.Boxes.Length - 1);
        var box = m.Boxes[b];
        r.Tick(1);
        var (bx, bz) = m.BoxPos(box, r.G.ClockSeconds + 1f / 60f);
        r.G.DebugPlace(r.Id(0), bx, bz, 0f, 0f, box.Y);
        r.Tick(2);
        var v = r.View(0);
        Assert.NotNull(v.Bd);
        Assert.True((v.Bd![b / 30] & (1 << (b % 30))) != 0);
        var f = (PopFrame)r.G.Snapshot();
        for (int n = 0; n < m.Boxes.Length; n++) Assert.Equal(f.Bx[n] == 0, v.Bd.Length > n / 30 && (v.Bd[n / 30] & (1 << (n % 30))) != 0);
        r.G.DebugPlace(r.Id(0), -20f, 20f, 0f);
        r.Tick(60 * 7);
        Assert.Null(r.View(1).Bd);
    }

    [Fact]
    public void A_smashed_breakable_wall_is_listed_in_Sg()
    {
        var r = new Rig(9);
        int s = Array.FindIndex(r.G.Model.Solids, x => x.Id == "mz4");
        Assert.True(s >= 0);
        var sol = r.G.Model.Solids[s];
        r.G.DebugPlace(r.Id(0), sol.X - 8f, sol.Z, MathF.PI / 2f, 15f);
        r.G.DebugRam(r.Id(0), 200);
        r.Tick(50);
        var v = r.View(0);
        Assert.NotNull(v.Sg);
        Assert.Contains(s, v.Sg!);
        Assert.Equal(((PopFrame)r.G.Snapshot()).Sg, v.Sg);
    }

    [Fact]
    public void A_shut_gate_is_listed_in_Gs_and_opens_again()
    {
        var r = new Rig(9);
        var plate = r.G.Model.Elements.First(e => e.Kind == "switchPlate");
        r.G.DebugPlace(r.Id(0), plate.X, plate.Z, 0f);
        r.Tick(3);
        var v = r.View(0);
        Assert.NotNull(v.Gs);
        Assert.Contains(plate.GateIndex, v.Gs!);
        Assert.Equal(((PopFrame)r.G.Snapshot()).Gs, v.Gs);
        r.G.DebugPlace(r.Id(0), -20f, 20f, 0f);
        r.Tick(60 * 5);
        Assert.Null(r.View(0).Gs);
    }

    [Fact]
    public void A_broken_ice_plate_is_listed_in_Br()
    {
        var r = new Rig(3);
        var plate = r.G.Model.Elements.First(e => e.Kind == "icePlate");
        int need = (int)plate.Data.V("breakAfter", 8f);
        for (int n = 0; n < need; n++)
        {
            r.G.DebugPlace(r.Id(0), plate.X, plate.Z, 0f, 0f, plate.Y);
            r.Tick(1);
            r.G.DebugPlace(r.Id(0), plate.X + plate.Data.R + 3f, plate.Z, 0f);
            r.Tick(1);
        }
        var v = r.View(0);
        Assert.NotNull(v.Br);
        Assert.Contains(plate.Index, v.Br!);
        Assert.Equal(((PopFrame)r.G.Snapshot()).Br, v.Br);
    }
}
