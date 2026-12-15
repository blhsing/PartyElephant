using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using PartyElephant.Core.Minigames;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Test hook <c>--rally-spots=DIR</c> (with <c>--rally-spots-only=a,b</c>, <c>--rally-spots-max=N</c>): fixed cameras at the scenery
/// (every shortcut trail from behind and from the front, every ice zone, every tunnel mouth) that wait during a normal race until a kart
/// drives through the trigger point, then cut there for a few frames and save "<c>&lt;lang&gt;_&lt;spot&gt;_&lt;n&gt;.png</c>" without the HUD.
/// (The winner at the finish is covered by <c>--celeb-shots</c>.)
/// With <c>--seed</c> both languages see the same karts at the same spots. Never active in a normal game.
/// </summary>
public partial class RallyView
{
    private sealed record Spot(string Label, Vector3 Cam, Vector3 Look, float Fov, Vector3 Trigger, float Radius)
    {
        public int Shots;
        /// <summary>Extra condition (a critter's moment), null = any time a kart is in the trigger circle.</summary>
        public Func<bool>? When { get; init; }
        public double LastAt = -99;
    }

    private List<Spot>? _spots;
    private Spot? _spotOn;
    private int _spotFrames;
    private string _spotDir = "";
    private int _spotMax = 3;

    private void SpotsStart()
    {
        if (Args.Value("rally-spots") is not { } dir || _scene is null || _model is null) return;
        var m = _model;
        var up = Vector3.Up;
        var spots = new List<Spot>();
        Vector3 P(float s, float d, float y = 0) { var p = m.PositionAt(s, d); return new Vector3(p.X, p.Y + y, p.Z); }
        foreach (var r in m.Routes)
        {
            string id = r.Route!.Id;
            Vector3 R(float s, float y = 0) { var p = r.PositionAt(Math.Clamp(s, 0, r.Length), 0); return new Vector3(p.X, p.Y + y, p.Z); }
            foreach (float f in new[] { 0.14f, 0.3f, 0.55f, 0.8f })
            {
                float s = r.Length * f;
                var a = r.PositionAt(s, 0);
                var fw = new Vector3(a.Tx, 0, a.Tz);
                float half = Math.Max(3.5f, a.Half);
                // from behind at kart height (the tour's trail stop), the kart about 15 m ahead of the lens
                spots.Add(new($"trail_{id}_{(int)(f * 100)}_back", R(s, 3.2f) - fw * 9f, R(s + 22f, 0.6f), 64, R(s + 6f), half));
                // from the front, the kart coming at the lens
                spots.Add(new($"trail_{id}_{(int)(f * 100)}_front", R(s + 24f, 2.4f), R(s, 0.8f), 58, R(s + 11f), half));
                // the same two closer: the kart about 10 m from the lens
                spots.Add(new($"trail_{id}_{(int)(f * 100)}_backnear", R(s, 3.2f) - fw * 9f, R(s + 22f, 0.6f), 64, R(s + 1.5f), half));
                spots.Add(new($"trail_{id}_{(int)(f * 100)}_frontnear", R(s + 24f, 2.4f), R(s, 0.8f), 58, R(s + 15f), half));
            }
            var c = r.PositionAt(r.Length * 0.42f, 0); var rt = new Vector3(-c.Tz, 0, c.Tx);
            spots.Add(new($"trail_{id}_bank", R(r.Length * 0.42f, 2.2f) + rt * (c.Half + 5.5f) - new Vector3(c.Tx, 0, c.Tz) * 7f,
                R(r.Length * 0.42f + 6f, 0.3f), 58, R(r.Length * 0.42f + 4f), Math.Max(3.5f, c.Half)));
        }
        for (int zi = 0; zi < m.Data.SurfaceZones.Length; zi++)
        {
            var z = m.Data.SurfaceZones[zi];
            if (z.Surface != RallySurface.Ice) continue;
            float sa = m.SAtU(z.U0);
            float half = m.PositionAt(sa, 0).Half;
            float dc = (z.LatMin + z.LatMax) * 0.5f * half;
            spots.Add(new($"ice_{zi}_back", P(sa - 15f, dc * 0.5f, 3.4f), P(sa + 5f, dc, 0.2f), 58, P(sa + 1f, dc * 0.5f), half + 1f));
            spots.Add(new($"ice_{zi}_front", P(sa + 26f, dc * 0.5f, 2.6f), P(sa + 2f, dc, 0.6f), 56, P(sa + 12f, dc * 0.5f), half + 1f));
            spots.Add(new($"ice_{zi}_backnear", P(sa - 15f, dc * 0.5f, 3.4f), P(sa + 5f, dc, 0.2f), 58, P(sa - 5f, dc * 0.5f), half + 1f));
            spots.Add(new($"ice_{zi}_frontnear", P(sa + 26f, dc * 0.5f, 2.6f), P(sa + 2f, dc, 0.6f), 56, P(sa + 16f, dc * 0.5f), half + 1f));
        }
        int n = 0;
        foreach (var t in _scene.TunnelMouths)
        {
            var o = t.Out; var rt = new Vector3(-o.Z, 0, o.X);
            float h = t.Half, cl = t.Ceil;
            spots.Add(new($"tun{n}_front", t.Pos + o * (h * 2.6f + 10f) + up * 3.2f, t.Pos + up * (cl * 0.55f), 58, t.Pos + o * 6f, h + 1f));
            spots.Add(new($"tun{n}_frontnear", t.Pos + o * (h * 2.6f + 10f) + up * 3.2f, t.Pos + up * (cl * 0.55f), 58, t.Pos + o * (h * 1.6f + 1f), h + 1f));
            spots.Add(new($"tun{n}_quarter", t.Pos + o * (h * 2.2f + 8f) + rt * (h * 2.4f + 10f) + up * 6f, t.Pos - o * 4f + up * (cl * 0.6f), 60, t.Pos + o * 3f, h + 1f));
            spots.Add(new($"tun{n}_inside", t.Pos - o * 12f + rt * (h * 0.35f) + up * 1.9f, t.Pos + o * 6f + up * 2.4f, 66, t.Pos + o * 2f, h + 1f));
            n++;
        }
        // the critters (RallyCritters): from the bank a little before the crossing, and from the road ahead looking back at the karts coming through
        foreach (var e in m.Elements)
        {
            if (e.Critter is not { } cr) continue;
            string lab = $"crit_{e.Data.Kind}";
            float half = cr.Half, sd = cr.Kind is RallyElementKind.SnowmanRoller or RallyElementKind.ElfThrower or RallyElementKind.Yeti ? -cr.Side : 1f;
            Vector3 W(float lat, float along, float y) { var (x, z) = cr.World(lat, along); return new Vector3(x, cr.Oy + y, z); }
            spots.Add(new($"{lab}_bank", W(sd * (half + 9f), -16f, 4.5f), W(0f, 1f, 1.2f), 60, P(e.Smid - 9f, 0), half + 2f));
            spots.Add(new($"{lab}_ahead", W(sd * 0.3f * half, 30f, 5f), W(0f, -2f, 1.2f), 56, P(e.Smid - 4f, 0), half + 2f));
            if (cr.Kind == RallyElementKind.Yeti)
            {
                // karts driving through the snow slide, low from the side of the road it leaves clear (tyres on the road, not buried in it)
                var crit = cr;
                spots.Add(new($"{lab}_slide", P(e.Smid - 10f, -cr.Side * (half + 3f), 1.6f), P(e.Smid + 2f, cr.Side * half * 0.4f, 0.3f), 58, P(e.Smid - 3f, 0), half + 1f)
                    { When = () => RallyCritters.SnowCover(crit, (float)(Clock.RenderTick / 60.0)) > crit.Cover * 0.9f });
                spots.Add(new($"{lab}_slidelow", P(e.Smid + 14f, cr.Side * half * 0.1f, 0.9f), P(e.Smid - 2f, cr.Side * half * 0.5f, 0.3f), 52, P(e.Smid - 1f, 0), half + 1f)
                    { When = () => RallyCritters.SnowCover(crit, (float)(Clock.RenderTick / 60.0)) > crit.Cover * 0.9f });
            }
        }
        // the new stretch from high above (Critter Country, sections after the carol stretch)
        foreach (var sec in new[] { "bells", "ridge", "workshop" })
        {
            var sc = m.Data.Sections.FirstOrDefault(x => x.Id == sec);
            if (sc is null) continue;
            float s0 = m.SAtU(sc.U0), s1 = sc.U1 >= m.Data.Points.Length ? m.Length : m.SAtU(sc.U1);
            var mid = P((s0 + s1) * 0.5f, 0);
            spots.Add(new($"overview_{sec}", mid + new Vector3(60f, 95f, 70f), mid, 60, P(s0 + 10f, 0), 12f));
        }
        // where the road meets its shoulders on every section of the new stretch: every ~80 m from 22 m up and to the side (both edges in view),
        // and at kart height a little off the centre line looking along the road; and each surface zone there from above and at kart height
        float newFrom = m.Data.Sections.FirstOrDefault(x => x.Id == "bells") is { } bs ? bs.U0 : float.MaxValue;
        foreach (var sc in m.Data.Sections)
        {
            if (sc.U0 < newFrom) continue;
            float s0 = m.SAtU(sc.U0), s1 = sc.U1 >= m.Data.Points.Length ? m.Length : m.SAtU(sc.U1);
            int k = 0;
            for (float s = s0 + 20f; s < s1 - 10f; s += 80f, k++)
            {
                var a = m.PositionAt(s, 0); var fw = new Vector3(a.Tx, 0, a.Tz); var rt = new Vector3(-a.Tz, 0, a.Tx);
                float sd = (k & 1) == 0 ? 1f : -1f;
                spots.Add(new($"edge_{sc.Id}_{k}_top", P(s - 14f, 0, 22f) + rt * sd * (a.Half + 6f), P(s + 6f, 0), 58, P(s - 20f, 0), a.Half + 2f));
                spots.Add(new($"edge_{sc.Id}_{k}_kart", P(s - 12f, -sd * a.Half * 0.4f, 1.6f), P(s + 20f, sd * a.Half * 0.6f, 0.4f), 64, P(s - 22f, 0), a.Half + 2f));
                // the same stretch with a kart in the picture (the trigger a dozen metres in front of the lens): its tyres on the road, nothing over it
                spots.Add(new($"edge_{sc.Id}_{k}_with", P(s - 16f, sd * a.Half * 0.45f, 1.5f), P(s + 6f, sd * a.Half * 0.45f, 0.4f), 60, P(s - 3f, 0), a.Half + 2f));
            }
        }
        for (int zi = 0; zi < m.Data.SurfaceZones.Length; zi++)
        {
            var z = m.Data.SurfaceZones[zi];
            if (z.U0 < newFrom || z.Surface == RallySurface.Boost) continue;
            float sa = m.SAtU(z.U0), sb = m.SAtU(z.U1), sm = (sa + sb) * 0.5f;
            var a = m.PositionAt(sm, 0); var rt = new Vector3(-a.Tz, 0, a.Tx);
            float side = z.LatMin + z.LatMax >= 0 ? 1f : -1f;
            spots.Add(new($"zone_{zi}_top", P(sm, 0, 30f) - rt * side * (a.Half + 10f), P(sm, side * a.Half * 0.7f), 56, P(sa - 15f, 0), a.Half + 2f));
            spots.Add(new($"zone_{zi}_kart", P(sa - 16f, -side * a.Half * 0.3f, 1.6f), P(sm, side * a.Half * 0.85f, 0.3f), 62, P(sa - 26f, 0), a.Half + 2f));
        }
        if (Args.Value("rally-spots-only") is { } only)
        {
            var keep = only.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            spots = spots.Where(s => keep.Any(k => s.Label.Contains(k, StringComparison.OrdinalIgnoreCase))).ToList();
        }
        _spots = spots;
        _spotDir = dir;
        _spotMax = Args.Int("rally-spots-max") ?? 3;
        Directory.CreateDirectory(dir);
        Log.Info("rally", $"spots: {spots.Count} kart spots -> {dir}");
    }

    private void SpotsUpdate(bool started)
    {
        bool santa = _santa is { CutActive: true };
        if (_spots is null || _split || !started || Ended || _rd.Busy || santa) { if (_spotOn is not null) SpotOff(); return; }
        if (_spotOn is null)
        {
            foreach (var s in _spots)
            {
                if (s.Shots >= _spotMax || Age - s.LastAt < 6 || s.When is { } w && !w()) continue;
                // a kart in the trigger circle (at the trigger height: not on a road passing above or below)
                if (_list.Any(k => k.Has && k.State != 6 && SpotFlat(k.Pos - s.Trigger) < s.Radius && Math.Abs(k.Pos.Y - s.Trigger.Y) < 4f))
                {
                    _spotOn = s; _spotFrames = 0;
                    Hud2D.Visible = false;
                    // the screen overlays too (the minigame badge, the clock), as --mg-end-shot does
                    foreach (var nd in ScreenRouter.Instance.GetChildren())
                        if (nd is CanvasLayer { Visible: true, Layer: >= 10 } cl) { cl.Visible = false; _spotHidden.Add(cl); }
                    break;
                }
            }
            if (_spotOn is null) return;
        }
        var sp = _spotOn;
        _cam.Fov = sp.Fov;
        _cam.LookAtFromPosition(sp.Cam, sp.Look, Vector3.Up);
        _cPos = sp.Cam; _cLook = sp.Look;
        if (++_spotFrames == 4)
        {
            string lang = I18n.Pick("en", "zh");
            string path = Path.Combine(_spotDir, $"{lang}_{sp.Label}_{sp.Shots}.png");
            Screenshot.Instance.SaveTo(path);
            Log.Info("rally", $"spot {sp.Label} #{sp.Shots} at tick {Clock.RenderTick:0}");
            sp.Shots++; sp.LastAt = Age;
            SpotOff();
        }
    }

    private readonly List<CanvasLayer> _spotHidden = new();

    private void SpotOff()
    {
        _spotOn = null;
        Hud2D.Visible = !Args.Has("rally-tour-nohud");
        foreach (var cl in _spotHidden) if (IsInstanceValid(cl)) cl.Visible = true;
        _spotHidden.Clear();
    }

    private static float SpotFlat(Vector3 v) => new Vector2(v.X, v.Z).Length();
}
