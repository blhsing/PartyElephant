using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using PartyElephant.Core.Minigames;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Test hook <c>--rally-tour</c> (with <c>--rally-tour-dir=DIR</c>, <c>--rally-tour-sec=2.2</c>, <c>--rally-tour-nohud</c>, <c>--rally-tour-only=a,b</c>):
/// puts the broadcast camera at a list of stops generated from the track data (every section from the side of the road and from behind a
/// kart's height, every landmark from the front, every shortcut fork, the start line), saves a PNG at each and quits after the last. Used to
/// review the dressing in both languages; never active in a normal game.
/// </summary>
public partial class RallyView
{
    private sealed record TourStop(string Label, Vector3 Pos, Vector3 Look, float Fov, int Rig = -1, int Rank = 0);
    private List<TourStop>? _tour;
    private int _tourIx = -1;
    private double _tourT, _tourDwell = 2.2;
    private string _tourDir = "";
    private bool _tourShot;

    private void TourStart()
    {
        if (!Args.Has("rally-tour") || _scene is null || _model is null) return;
        var up = Vector3.Up;
        var m = _model;
        var stops = new List<TourStop>();
        if (Args.Has("rally-tour-karts"))
        {
            // kart-aimed tour (cameras computed live around a racing kart at each stop): chase, side, low front, helicopter, three-quarter, per rank
            string[] rigs = ["chase", "side", "low", "heli", "front", "wake"];
            for (int i = 0; i < (Args.Has("rally-tour-wake") ? 24 : 20); i++) stops.Add(new($"kart_{rigs[i % rigs.Length]}_{i / rigs.Length}", Vector3.Zero, Vector3.Zero, 55, i % rigs.Length, (i * 3) % 7));
            _tour = stops; _tourDir = Args.Value("rally-tour-dir") ?? Path.Combine(Path.GetTempPath(), "rally_tour");
            Directory.CreateDirectory(_tourDir); _tourDwell = Args.Seconds("rally-tour-sec") ?? 2.2; _tourT = Args.Seconds("rally-tour-delay") ?? 8.0; _tourIx = 0;
            Log.Info("rally", $"tour: {stops.Count} kart stops -> {_tourDir}"); return;
        }
        Vector3 P(float s, float d, float y = 0) { var p = m.PositionAt(s, d); return new Vector3(p.X, p.Y + y, p.Z); }
        Vector3 T(float s) { var p = m.PositionAt(s, 0); return new Vector3(p.Tx, 0, p.Tz); }
        if (Args.Has("rally-tour-tunnels"))
        {
            // every tunnel mouth: straight on from the road, a three-quarter view of the headwall and the hill, a high side view of the mass,
            // and from inside the bore looking out
            int n = 0;
            foreach (var t in _scene.TunnelMouths)
            {
                var o = t.Out; var rt = new Vector3(-o.Z, 0, o.X);
                float h = t.Half, c = t.Ceil;
                stops.Add(new($"tun{n}_front", t.Pos + o * (h * 2.6f + 10f) + up * 3.2f, t.Pos + up * (c * 0.55f), 58));
                stops.Add(new($"tun{n}_quarter", t.Pos + o * (h * 2.2f + 8f) + rt * (h * 2.4f + 10f) + up * 6f, t.Pos - o * 4f + up * (c * 0.6f), 60));
                stops.Add(new($"tun{n}_mass", t.Pos - o * 14f + rt * (h * 3.5f + 34f) + up * 16f, t.Pos - o * 14f + up * (c * 0.6f), 60));
                stops.Add(new($"tun{n}_inside", t.Pos - o * 12f + rt * (h * 0.35f) + up * 1.9f, t.Pos + o * 6f + up * 2.4f, 66));
                stops.Add(new($"tun{n}_deep", t.Pos - o * 4f - rt * (h * 0.5f) + up * 2.2f, t.Pos - o * 30f + up * (c * 0.45f), 62));
                n++;
            }
            _tour = stops; _tourDir = Args.Value("rally-tour-dir") ?? Path.Combine(Path.GetTempPath(), "rally_tour");
            Directory.CreateDirectory(_tourDir); _tourDwell = Args.Seconds("rally-tour-sec") ?? 2.2; _tourT = 3.0; _tourIx = 0;
            Log.Info("rally", $"tour: {stops.Count} tunnel stops -> {_tourDir}"); return;
        }
        if (Args.Value("rally-tour-at") is { Length: > 0 } at)
        {
            // chosen spots of the main loop, "s:d[:route]" (arc length, lateral offset; route = a shortcut's id, s along it): a chase view 7 m behind
            // and 2.6 m up, a kart's-eye view, and a high side view (to check what the road looks like there, e.g. a reported slab over the lane)
            foreach (var spec in at.Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                var parts = spec.Split(':');
                float s = float.Parse(parts[0], System.Globalization.CultureInfo.InvariantCulture), d = parts.Length > 1 ? float.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture) : 0f;
                var pm = parts.Length > 2 ? m.Pieces.FirstOrDefault(p => p.RouteId == parts[2]) ?? m : m;
                Vector3 Q(float ss, float dd, float y) { var p = pm.PositionAt(ss, dd); return new Vector3(p.X, p.Y + y, p.Z); }
                var rt = Q(s, d + 1f, 0) - Q(s, d, 0); rt = new Vector3(rt.X, 0, rt.Z).Normalized();
                string lb = $"at_{(pm == m ? "" : parts[2] + "_")}{s:0}_{d:0.#}";
                stops.Add(new(lb + "_chase", Q(s - 7f, d, 2.6f), Q(s + 6f, d, 0.8f), 55));
                stops.Add(new(lb + "_low", Q(s - 6f, d, 1.0f), Q(s + 10f, d, 0.7f), 60));
                stops.Add(new(lb + "_side", Q(s - 10f, d, 9f) + rt * 22f, Q(s, d, 0), 55));
                if (Args.Has("rally-tour-air")) stops.Add(new(lb + "_air", Q(s - 11f, d, 20f), Q(s + 2f, d, 0), 60));   // the old top-down helicopter view
            }
            _tour = stops; _tourDir = Args.Value("rally-tour-dir") ?? Path.Combine(Path.GetTempPath(), "rally_tour");
            Directory.CreateDirectory(_tourDir); _tourDwell = Args.Seconds("rally-tour-sec") ?? 2.2; _tourT = Args.Seconds("rally-tour-delay") ?? 3.0; _tourIx = 0;
            Log.Info("rally", $"tour: {stops.Count} chosen stops -> {_tourDir}"); return;
        }
        stops.Add(new("start", P(m.StartS - 38, m.PositionAt(m.StartS, 0).Half + 7, 3.2f), P(m.StartS + 6, 0, 3f), 62));
        {
            // the drivers: a close look at the grid from the front-left
            float hs0 = m.PositionAt(m.StartS, 0).Half;
            var k0 = _list.FirstOrDefault(x => x.Has);
            stops.Add(new("drivers", P(m.StartS - 3.5f, -hs0 * 0.55f, 1.9f), P(m.StartS - 10f, -hs0 * 0.1f, 0.9f), 45));
        }
        // close-ups: powder on the verge, a drift against a prop, flakes in front of the lens
        {
            float hs = m.PositionAt(m.StartS + 40, 0).Half;
            stops.Add(new("snow_close", P(m.StartS + 40, hs + 3.2f, 0.75f), P(m.StartS + 52, hs + 5.5f, 0.2f), 55));
            stops.Add(new("snow_bank", P(m.StartS + 70, hs + 4.5f, 1.2f), P(m.StartS + 78, hs + 4.5f, 0.9f), 50));
            stops.Add(new("snowfall", P(m.StartS + 20, hs + 2f, 2.4f), P(m.StartS + 60, hs + 9f, 3.2f), 40));
        }
        foreach (var sec in m.Data.Sections)
        {
            float sa = m.SAtU(sec.U0), sb = m.SAtU(sec.U1 >= m.Data.Points.Length ? m.Data.Points.Length : sec.U1);
            if (sb < sa) sb = m.Length;
            float s = sa + (sb - sa) * 0.35f;
            float half = m.PositionAt(s, 0).Half;
            float lookAhead = Math.Min(40f, (sb - sa) * 0.5f);
            // the side camera stands clear of tall props and landmarks (never inside a striped tree) and above the ground
            bool Clear(Vector3 c)
            {
                foreach (var (op, r, h) in _scene.Occluders)
                    if (new Vector2(c.X - op.X, c.Z - op.Z).Length() < r + 5f && c.Y < op.Y + h + 4f) return false;
                if (_scene.LineBlocked(c, P(s + lookAhead, -half * 0.25f, 1.2f), 6f)) return false;
                return c.Y > _scene.Terrain.Height(c.X, c.Z) + 1.2f;
            }
            var side = P(s - 6, half + 9.5f, 3.4f);
            bool anyClear = false;
            foreach (float off in new[] { 9.5f, 14f, 20f, 28f })
            {
                bool got = false;
                foreach (int sd in new[] { 1, -1 })
                {
                    foreach (float ds in new[] { -6f, -14f, 2f, -24f, 10f })
                    {
                        var c = P(s + ds, sd * (half + off), 3.4f);
                        if (Clear(c)) { side = c; got = true; break; }
                    }
                    if (got) break;
                }
                if (got) { anyClear = true; break; }
            }
            if (!anyClear) side = P(s - 6, half + 9.5f, 9.5f);        // nowhere clear at eye height: look down from above the crowd
            stops.Add(new($"{sec.Id}_side", side, P(s + lookAhead, -half * 0.25f, 1.2f), 62));
            float s2 = sa + (sb - sa) * 0.6f;
            stops.Add(new($"{sec.Id}_chase", P(s2, 0, 4.4f) - T(s2) * 13f, P(s2 + 28, 0, 1.6f), 66));
        }
        foreach (var l in m.Data.Landmarks)
        {
            var front = new Vector3(MathF.Sin(l.Heading), 0, -MathF.Cos(l.Heading));
            var c = new Vector3(l.X, l.Y, l.Z);
            stops.Add(new($"lm_{l.Id}", c + front * (l.Height * 1.7f + 12) + up * (l.Height * 0.45f + 4), c + up * (l.Height * 0.42f), 62));
            var side = new Vector3(front.Z, 0, -front.X);
            stops.Add(new($"lm_{l.Id}_b", c + (front * 0.5f + side) * (l.Height * 1.5f + 12) + up * (l.Height * 0.3f + 6), c + up * (l.Height * 0.4f), 62));
        }
        foreach (var r in m.Routes)
        {
            float fork = m.SAtU(r.Route!.FromU);
            stops.Add(new($"fork_{r.Route!.Id}", P(fork - 46, 0, 4.6f), P(fork + 10, 0, 2f), 66));
            stops.Add(new($"route_{r.Route!.Id}", r.PositionAt(r.Length * 0.4f, 0).X is var rx ? new Vector3(rx, r.PositionAt(r.Length * 0.4f, 0).Y + 4.5f, r.PositionAt(r.Length * 0.4f, 0).Z) - new Vector3(r.PositionAt(r.Length * 0.4f, 0).Tx, 0, r.PositionAt(r.Length * 0.4f, 0).Tz) * 12f : Vector3.Zero,
                new Vector3(r.PositionAt(r.Length * 0.4f + 25, 0).X, r.PositionAt(r.Length * 0.4f + 25, 0).Y + 1.6f, r.PositionAt(r.Length * 0.4f + 25, 0).Z), 66));
        }
        // along every shortcut (the unpaved trails): from behind at kart height and from the bank
        foreach (var r in m.Routes)
        {
            foreach (float f in new[] { 0.14f, 0.3f, 0.55f, 0.8f })
            {
                var a = r.PositionAt(r.Length * f, 0); var b = r.PositionAt(Math.Min(r.Length, r.Length * f + 22f), 0);
                var fw = new Vector3(a.Tx, 0, a.Tz);
                stops.Add(new($"trail_{r.Route!.Id}_{(int)(f * 100)}", new Vector3(a.X, a.Y + 3.2f, a.Z) - fw * 9f, new Vector3(b.X, b.Y + 0.6f, b.Z), 64));
            }
            var c = r.PositionAt(r.Length * 0.42f, 0); var rt = new Vector3(-c.Tz, 0, c.Tx);
            var look = r.PositionAt(r.Length * 0.42f + 6f, 0);
            stops.Add(new($"trail_{r.Route!.Id}_bank", new Vector3(c.X, c.Y + 2.2f, c.Z) + rt * (c.Half + 5.5f) - new Vector3(c.Tx, 0, c.Tz) * 7f, new Vector3(look.X, look.Y + 0.3f, look.Z), 58));
        }
        // the start of every ice and snow zone of the main loop (the natural edge), and every boost pad
        for (int zi = 0; zi < m.Data.SurfaceZones.Length; zi++)
        {
            var z = m.Data.SurfaceZones[zi];
            float sa = m.SAtU(z.U0);
            float dc = (z.LatMin + z.LatMax) * 0.5f * m.PositionAt(sa, 0).Half;
            if (z.Surface is RallySurface.Ice or RallySurface.Snow or RallySurface.Slush or RallySurface.DeepSnow)
                stops.Add(new($"zone_{z.Surface.ToString().ToLowerInvariant()}_{zi}", P(sa - 15f, dc * 0.5f, 3.4f), P(sa + 5f, dc, 0.2f), 58));
            else if (z.Surface == RallySurface.Boost)
                stops.Add(new($"boost_{zi}", P(sa - 9f, dc - 2.5f, 2.6f), P(sa + 3f, dc, 0.1f), 55));
        }
        // every speed strip of the main loop (green chevrons boost, red chevrons slow), from behind and a little above
        foreach (var e in m.Elements.Where(e => e.Kind is RallyElementKind.BoostStrip or RallyElementKind.SlowStrip))
        {
            float dc = (e.LatMin + e.LatMax) * 0.5f * e.Half;
            string kind = e.Kind == RallyElementKind.BoostStrip ? "boost" : "slow";
            stops.Add(new($"strip_{kind}_{e.Data.Id}", P(e.S0 - 9f, dc - 2.5f, 3.0f), P(e.S0 + 4f, dc, 0.1f), 55));
        }
        // an aerial of the whole circuit
        var mid = new Vector3((_scene.Min.X + _scene.Max.X) / 2, 0, (_scene.Min.Y + _scene.Max.Y) / 2);
        float ext = Math.Max(_scene.Max.X - _scene.Min.X, _scene.Max.Y - _scene.Min.Y);
        stops.Add(new("aerial", mid + new Vector3(0, ext * 0.75f, ext * 0.65f), mid, 50));
        if (Args.Value("rally-tour-only") is { } only)
        {
            var keep = only.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            stops = stops.Where(s => keep.Any(k => s.Label.Contains(k, StringComparison.OrdinalIgnoreCase))).ToList();
        }
        _tour = stops;
        _tourDir = Args.Value("rally-tour-dir") ?? Path.Combine(Path.GetTempPath(), "rally_tour");
        Directory.CreateDirectory(_tourDir);
        _tourDwell = Args.Seconds("rally-tour-sec") ?? 2.2;
        _tourT = 3.0;                              // let the first frames and the grid settle
        _tourIx = 0;
        Log.Info("rally", $"tour: {stops.Count} stops -> {_tourDir}");
    }

    private void TourUpdate()
    {
        if (_tour is null || _tourIx < 0 || _split) return;
        if (_tourIx >= _tour.Count) return;
        _tourT -= GetProcessDeltaTime();
        var s = _tour[_tourIx];
        K? tk = null;
        if (s.Rig >= 0)
        {
            var live = _list.Where(k => k.Has && k.State != 6).OrderBy(k => k.Place).ToList();
            tk = live.Count == 0 ? null : live[Math.Min(s.Rank, live.Count - 1)];
            if (s.Rig == 5) tk = live.FirstOrDefault(k => k.SkBrakeT > 0.2f || k.SkDriftT > 0.5f) ?? tk;       // the wake of a kart that is sliding or braking right now
            if (tk is not null)
            {
                var up = Vector3.Up; var fw = new Vector3(Mathf.Sin(tk.Yaw), 0, -Mathf.Cos(tk.Yaw)); var rt = new Vector3(-fw.Z, 0, fw.X);
                Vector3 p, l = tk.Pos + up * 0.7f; float fv = 55;
                switch (s.Rig)
                {
                    case 0: p = tk.Pos - fw * 7f + up * 2.6f; l = tk.Pos + fw * 3f + up * 0.8f; break;
                    case 1: p = tk.Pos + rt * 6f + fw * 2f + up * 2.2f; fv = 50; break;
                    case 2: p = tk.Pos + fw * 10f + rt * 3f + up * 1.7f; fv = 44; break;
                    case 3: p = tk.Pos - fw * 9f + up * 15f; l = tk.Pos + fw * 4f; fv = 50; break;
                    case 5: p = tk.Pos - fw * 2.5f + up * 2.4f + rt * 0.5f; l = tk.Pos - fw * 11f; fv = 62; break;
                    default: p = tk.Pos + fw * 7f - rt * 4.5f + up * 2.4f; fv = 50; break;
                }
                _guardShotNo = 5000 + _tourIx;
                p = ClearView(tk, p, 0.1);
                p.Y = Math.Max(p.Y, _scene!.Terrain.Height(p.X, p.Z) + 1.5f);
                p.Y = Math.Max(p.Y, _scene.MassFloor(p));
                s = s with { Pos = p, Look = l, Fov = FrameFov(p, tk.Pos, fv, 0.22f) };
            }
        }
        _cam.Fov = s.Fov;
        _cam.LookAtFromPosition(s.Pos, s.Look, Vector3.Up);
        _cPos = s.Pos; _cLook = s.Look;
        if (Args.Has("rally-tour-nohud")) Hud2D.Visible = false;
        if (!_tourShot && _tourT < _tourDwell - 1.3)
        {
            _tourShot = true;
            string lang = I18n.Pick("en", "zh");
            string path = Path.Combine(_tourDir, $"{lang}_{_tourIx:00}_{s.Label}.png");
            Screenshot.Instance.SaveTo(path);
            if (tk is not null) { bool vis = GuardSees(tk, out float fr); Log.Info("rally", $"tour kart {s.Label}: subject visible={vis} frame height {fr * 100:0}% {_guardWhy}"); }
        }
        if (_tourT <= 0)
        {
            _tourIx++; _tourT = _tourDwell; _tourShot = false;
            if (_tourIx >= _tour.Count) { Log.Info("rally", "tour done"); App.Instance.Quit(); }
        }
    }
}
