using System.Numerics;
using PartyElephant.Game.Highlights;
using PartyElephant.Game.Rally;

namespace PartyElephant.Tests;

/// <summary>
/// The helicopter (空拍) films a chase, never a lone kart: the broadcast director's Overview shot only exists while a pack of at least two
/// karts still racing within <see cref="RallyShotDirector.PackGap"/> is on the track (it targets the pack's front and last kart), and the
/// highlight layer's Heli rig only with a second kart within <see cref="HighlightDirector.HeliPackRange"/>; its pose is a high oblique view
/// (35 to 55 degrees down to the karts, looking ahead), not top-down.
/// </summary>
public class GameRallyHeliTests
{
    private static readonly DirTrack Track = new(1000f, 3, new Vector3(0, 0, 0));

    private static DirKart K(int id, int place, float progress, int state = 0, bool fin = false) =>
        new(id, new Vector3(0, 0, -progress), 0, 25f, place, state, progress, fin);

    private static void Run(RallyShotDirector d, double seconds, List<DirKart> karts, double t0 = 30)
    {
        for (double t = 0; t < seconds; t += 1 / 30.0) d.Update(1 / 30.0, t0 + t, true, false, karts, Track);
    }

    [Fact]
    public void Karts_that_all_drive_alone_never_get_the_helicopter()
    {
        var d = new RallyShotDirector();
        // eight karts 100 m apart: no pack anywhere
        var f = Enumerable.Range(0, 8).Select(i => K(i + 1, i + 1, 2500 - i * 100)).ToList();
        for (int i = 0; i < 30 * 90; i++) { d.Update(1 / 30.0, 30 + i / 30.0, true, false, f, Track); Assert.NotEqual(ShotKind.Overview, d.Kind); }
    }

    [Fact]
    public void The_finishers_on_their_victory_lap_are_no_pack_but_a_chase_behind_them_is()
    {
        // the first six are home (as in the user's screenshot: one finished kart alone on the ice), the last two race 25 m apart
        var f = new List<DirKart>();
        for (int i = 0; i < 6; i++) f.Add(K(i + 1, i + 1, 3000 + i * 3, state: 5, fin: true));
        Assert.Null(RallyShotDirector.Pack(f));
        f.Add(K(7, 7, 2900)); f.Add(K(8, 8, 2875));
        var p = RallyShotDirector.Pack(f);
        Assert.NotNull(p);
        Assert.Equal((7, 8, 2), (p!.Value.Front, p.Value.Rear, p.Value.Count));
        var d = new RallyShotDirector();
        bool saw = false;
        for (int i = 0; i < 30 * 60 && !saw; i++)
        {
            d.Update(1 / 30.0, 30 + i / 30.0, true, false, f, Track);
            if (d.Kind == ShotKind.Overview) { saw = true; Assert.Equal((7, 8), (d.Target, d.Target2)); }
        }
        Assert.True(saw, "the chase of the last two should get the helicopter now and then");
    }

    [Fact]
    public void The_helicopter_leaves_at_once_when_its_pack_breaks_up()
    {
        var d = new RallyShotDirector();
        // two karts close together at the front, six more each alone far behind
        var f = new List<DirKart> { K(1, 1, 2900), K(2, 2, 2880) };
        for (int q = 0; q < 6; q++) f.Add(K(3 + q, 3 + q, 2400 - q * 150));
        int i = 0;
        for (; i < 30 * 120 && d.Kind != ShotKind.Overview; i++) d.Update(1 / 30.0, 30 + i / 30.0, true, false, f, Track);
        Assert.Equal(ShotKind.Overview, d.Kind);
        // one second in, kart 2 is carried back 300 m: no pack any more, the shot cuts away well before its 3.5 s minimum
        for (int k = 0; k < 30; k++, i++) d.Update(1 / 30.0, 30 + i / 30.0, true, false, f, Track);
        f[1] = K(2, 2, 2580);
        d.Update(1 / 30.0, 30 + i / 30.0, true, false, f, Track);
        Assert.NotEqual(ShotKind.Overview, d.Kind);
    }

    [Fact]
    public void The_pack_is_the_front_most_group_of_two_or_more()
    {
        var f = new List<DirKart> { K(1, 1, 900), K(2, 2, 700), K(3, 3, 680), K(4, 4, 650), K(5, 5, 300), K(6, 6, 290) };
        var p = RallyShotDirector.Pack(f)!.Value;
        Assert.Equal((2, 4, 3), (p.Front, p.Rear, p.Count));
    }

    private static HlKart H(int id, float x, float z, int state = 0) => new(id, new Vector3(x, 0, z), 0, 25, state, id);

    [Fact]
    public void The_highlight_helicopter_needs_a_second_kart_close_by()
    {
        var shortcut = new HlEvent(HlKind.Shortcut, 1, 1, -1, Vector3.Zero, 1, 1);
        var alone = new Dictionary<int, HlKart> { [1] = H(1, 0, 0), [2] = H(2, 0, 90) };
        Assert.Equal(-1, HighlightDirector.PackMate(shortcut, alone[1], alone));
        var chase = new Dictionary<int, HlKart> { [1] = H(1, 0, 0), [2] = H(2, 0, 90), [3] = H(3, 2, 18) };
        Assert.Equal(3, HighlightDirector.PackMate(shortcut, chase[1], chase));

        // a lone kart's shortcut never gets the Heli rig, whichever way the rotation stands
        for (int n = 0; n < 4; n++)
        {
            var d = new HighlightDirector();
            for (int k = 0; k < n; k++) { d.Push(shortcut with { Time = k * 20, Actor = 1 }, alone); for (int s = 0; s < 30 * 10; s++) d.Update(1 / 30.0, alone); }
            if (d.Push(shortcut with { Time = 100 }, alone)) { d.Update(1 / 30.0, alone); if (d.Current is { } c) Assert.NotEqual(CamRig.Heli, c.Rig); }
        }
    }

    [Fact]
    public void The_helicopter_looks_down_at_a_high_oblique_angle_and_ahead()
    {
        var rigs = new CamRigs();
        var s = new HlKart(1, new Vector3(0, 0, 0), 0, 25, 0, 1);       // heading 0 = -z
        var o = new HlKart(2, new Vector3(1.5f, 0, 14), 0, 25, 0, 2);
        var pose = rigs.Compute(new RigIn(CamRig.Heli, 0.5, s, o, Vector3.Zero, -Vector3.UnitZ, 1, null, Vector3.Zero, -Vector3.UnitZ, 8, 0), 1 / 30.0);
        var mid = (s.Pos + o.Pos) / 2;
        var toPair = mid - pose.Pos;
        float down = MathF.Atan2(-toPair.Y, new Vector2(toPair.X, toPair.Z).Length()) * 180 / MathF.PI;
        Assert.InRange(down, 35, 55);
        var aim = pose.Look - pose.Pos;
        float aimDown = MathF.Atan2(-aim.Y, new Vector2(aim.X, aim.Z).Length()) * 180 / MathF.PI;
        Assert.True(aimDown < down - 8, $"the lens aims ahead of the karts (aim {aimDown:0} deg down, karts {down:0} deg)");
        Assert.True(aimDown - pose.Fov / 2 < 0, "the top of the picture reaches the horizon");
        Assert.True(pose.Pos.Z > mid.Z, "behind the karts");
        Assert.True(pose.Look.Z < s.Pos.Z, "looking ahead along the road");
    }
}
