using System;
using System.Collections.Generic;
using Godot;
using PartyElephant.Core.Minigames;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// The kart talents on the track (KartTalents; the sim side is JingleRally.Talents): group-hug hearts and the soot cloud over a kart (status bits 4
/// and 8, the same pieces as Jingle Pop, KartTalentFx), candy sparkles while Sugar Rush rams (bit 128), the ice rinks on the road (frame Ri), the tow
/// tether from a tower's nose to the kart it hooked (RallyKart.Tw, KartTether), and the bursts and sounds of the talent events. All on the live layer:
/// the replay copies of the karts do not carry them.
/// </summary>
public partial class RallyView
{
    private sealed class TalentBits
    {
        public MeshInstance3D? Hearts, Soot;
        public double SugarAt, SootAt;
    }

    private readonly Dictionary<int, TalentBits> _talentBits = new();
    private readonly Dictionary<(int O, float X, float Z), (Node3D Node, double GlintAt)> _rinks = new();
    private readonly HashSet<(int, float, float)> _rinkSeen = new();
    private readonly List<(int, float, float)> _rinkGone = new();
    private readonly Dictionary<int, (KartTether Rope, float Alpha, int Target)> _tethers = new();
    private readonly Dictionary<int, double> _towThrown = new();
    private Node3D? _rinkRoot;

    private static readonly Color Candy = new("FF4F6E");
    private static readonly Color Love = new("FF6F91");
    private static readonly Color SootGrey = new(0.36f, 0.34f, 0.34f);

    // test switch --talent-shots=<dir>: a screenshot 0.4 s after each of the first 12 talent events that a camera is close to and sees (TalentShot)
    private readonly string? _talentShotDir = Args.Value("talent-shots");
    private readonly string[] _talentShotKinds = (Args.Value("talent-shot-kinds") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries);      // only these event kinds (empty = all)
    private double _talentShotAt = -1;
    private string _talentShotName = "";
    private int _talentShots;

    private void TalentShot(string kind, Vector3 at)
    {
        if (_talentShotDir is null || _talentShotAt >= 0 || _talentShots >= 12 || !Near(at, 40) || !InView(at)) return;
        if (_talentShotKinds.Length > 0 && Array.IndexOf(_talentShotKinds, kind) < 0) return;
        _talentShotAt = Age + (kind == "tow" ? 0.8 : 0.4);
        _talentShotName = $"{_talentShots++:00}_{kind}";
    }

    private bool InView(Vector3 p)
    {
        if (_split) { foreach (var c in _cells) if (c.Cam.IsPositionInFrustum(p)) return true; return false; }
        return _cam.IsPositionInFrustum(p);
    }

    private void UpdateTalents(double dt)
    {
        UpdateStatusBits();
        UpdateRinks();
        UpdateTethers(dt);
        if (_talentShotDir is not null && _talentShotAt >= 0 && Age >= _talentShotAt)
        {
            _talentShotAt = -1;
            System.IO.Directory.CreateDirectory(_talentShotDir);
            string path = System.IO.Path.Combine(_talentShotDir, _talentShotName + ".png");
            Log.Info("test", $"--talent-shots: {path}");
            Screenshot.Instance.SaveTo(path);
        }
    }

    // ---- hearts, soot and the Sugar Rush sparkles (status bits)

    private void UpdateStatusBits()
    {
        float t = (float)Age;
        foreach (var k in _list)
        {
            int fx = k.Has ? k.B.Fx ?? 0 : 0;
            bool alive = k.State is 0 or 1 or 2 or 5;
            if (fx == 0 && !_talentBits.ContainsKey(k.Id)) continue;
            if (!_talentBits.TryGetValue(k.Id, out var b)) _talentBits[k.Id] = b = new TalentBits();

            bool love = alive && (fx & KartTalents.FxLove) != 0;
            if (love)
            {
                b.Hearts ??= AddToKart(k, KartTalentFx.Hearts());
                b.Hearts.Visible = true;
                b.Hearts.Position = new Vector3(0, 2.3f + 0.08f * Mathf.Sin(t * 4f), 0);
                b.Hearts.Rotation = new Vector3(0, t * 2.4f, 0);
                b.Hearts.Scale = Vector3.One * 1.15f * (1f + 0.08f * Mathf.Sin(t * 8f));
            }
            else if (b.Hearts is not null) b.Hearts.Visible = false;

            bool soot = alive && (fx & KartTalents.FxSoot) != 0;
            if (soot)
            {
                b.Soot ??= AddToKart(k, KartTalentFx.Soot());
                b.Soot.Visible = true;
                b.Soot.Position = new Vector3(0, 1.4f, 0);
                b.Soot.Rotation = new Vector3(0, -t * 0.9f, 0);
                b.Soot.Scale = Vector3.One * 1.25f * (1f + 0.1f * Mathf.Sin(t * 2.2f));
                if (MgParticles.ItemAtlas is not null)
                {
                    // rendered smoke wisps billow round the driver instead of the grey balls
                    b.Soot.Visible = false;
                    if (Age - b.SootAt > 0.09 && Near(k.Pos, 90))
                    {
                        b.SootAt = Age;
                        var d = Fx.RandDir(); d.Y = Mathf.Abs(d.Y) * 0.5f;
                        Fx.Emit(MgParticles.Shape.Smoke, k.Pos + Vector3.Up * 1.3f + d * 0.8f, k.Fwd * k.Speed * 0.85f + d * 0.6f + Vector3.Up * 0.4f, SootGrey.Darkened(0.35f),
                            Fx.Rand(0.8f, 1.1f), 1.1f, 2.2f, -0.2f, 1.2f, Fx.Rand(-1f, 1f), 0.75f);
                    }
                }
            }
            else if (b.Soot is not null) b.Soot.Visible = false;

            // Sugar Rush: red and white candy sparkles streaming off the kart's flanks, a pink glint over the nose now and then
            bool ram = alive && (fx & KartTalents.FxRam) != 0;
            if (ram && Age - b.SugarAt > 0.05 && Near(k.Pos, 90))
            {
                b.SugarAt = Age;
                var side = new Vector3(-k.Fwd.Z, 0, k.Fwd.X);
                var vel = k.Fwd * k.Speed;
                for (int s = -1; s <= 1; s += 2)
                {
                    var p = k.Pos + side * (s * 0.9f) + Vector3.Up * Fx.Rand(0.4f, 1.2f) - k.Fwd * Fx.Rand(0f, 0.8f);
                    Fx.Emit(MgParticles.Shape.Sparkle, p, vel * 0.7f + side * (s * Fx.Rand(0.5f, 1.5f)) + Vector3.Up * Fx.Rand(0.3f, 1.2f),
                        Fx.Rand(0, 1) < 0.5f ? Candy : Mg.Cream, 0.45f, 0.32f, 0.04f, 2f, 1.5f, 4f);
                }
                if (Fx.Rand(0, 1) < 0.25f) Fx.Emit(MgParticles.Shape.Star, k.Pos + k.Fwd * 1.6f + Vector3.Up * 0.8f, vel * 0.9f, Candy, 0.3f, 0.5f, 0.1f);
            }
        }
    }

    private MeshInstance3D AddToKart(K k, MeshInstance3D m)
    {
        m.Layers = LiveLayer;
        k.Root.AddChild(m);
        return m;
    }

    // ---- ice rinks (frame Ri)

    private void UpdateRinks()
    {
        var ri = _cur?.Ri;
        if ((ri is null || ri.Length == 0) && _rinks.Count == 0) return;
        if (_rinkRoot is null) { _rinkRoot = new Node3D { Name = "Rinks" }; _world.AddChild(_rinkRoot); }
        _rinkSeen.Clear();
        if (ri is not null)
        {
            foreach (var r in ri)
            {
                var key = (r.O, r.X, r.Z);
                _rinkSeen.Add(key);
                if (!_rinks.TryGetValue(key, out var e))
                {
                    var n = new Node3D { Name = "Rink" };
                    _rinkRoot.AddChild(n);
                    KartTalentFx.Rink(n, LiveLayer, r.R);
                    n.Rotation = new Vector3(0, -((r.O * 2.4f) % Mathf.Tau), 0);     // the same heading as the phone draws it (owner * 2.4)
                    e = (n, Age);
                    if (Near(new Vector3(r.X, r.Y, r.Z), 80)) Fx.Puff(new Vector3(r.X, r.Y + 0.4f, r.Z), 1.2f, 6, Mg.IceLight);
                }
                // grow in quickly, shrink and thin out over the last 15 % of its life
                float fadeEnd = Mathf.Clamp((1f - r.A) / 0.15f, 0f, 1f);
                e.Node.Position = new Vector3(r.X, r.Y + 0.1f, r.Z);
                e.Node.Scale = Vector3.One * Mg.EaseOutBack(Mathf.Min(1f, r.A * 10f)) * (0.3f + 0.7f * fadeEnd);
                if (Age - e.GlintAt > 0.15)
                {
                    e.GlintAt = Age;
                    float d = Fx.Rand(0, r.R * 0.9f), a = Fx.Rand(0, Mathf.Tau);
                    Fx.Emit(MgParticles.Shape.Sparkle, new Vector3(r.X + Mathf.Sin(a) * d, r.Y + 0.3f, r.Z + Mathf.Cos(a) * d), Vector3.Up * 0.3f, Colors.White, 0.5f, 0.26f, 0.03f);
                }
                _rinks[key] = e;
            }
        }
        _rinkGone.Clear();
        foreach (var key in _rinks.Keys) if (!_rinkSeen.Contains(key)) _rinkGone.Add(key);
        foreach (var key in _rinkGone) { _rinks[key].Node.QueueFree(); _rinks.Remove(key); }
    }

    // ---- tow tethers (RallyKart.Tw)

    private void UpdateTethers(double dt)
    {
        foreach (var k in _list)
        {
            int? tw = k.Has ? k.B.Tw : null;
            bool on = tw is { } tid && Find(tid) is { Has: true } && !ReplayShown && k.State is 0 or 1 or 2;
            if (!on && !_tethers.ContainsKey(k.Id)) continue;
            if (!_tethers.TryGetValue(k.Id, out var t))
            {
                var rope = new KartTether(LiveLayer) { Thick = 1.8f };
                _world.AddChild(rope);
                if (_towThrown.TryGetValue(k.Id, out double at) && Age - at < 0.5) rope.Shoot(Age);
                t = (rope, 0f, tw ?? -1);
            }
            if (on) t.Target = tw!.Value;
            t.Alpha = Mathf.MoveToward(t.Alpha, on ? 1f : 0f, (float)dt * (on ? 10f : 5f));
            var q = Find(t.Target);
            if (q is null || t.Alpha <= 0.01f) { t.Rope.QueueFree(); _tethers.Remove(k.Id); continue; }
            var from = k.Pos + k.Fwd * 1.3f + Vector3.Up * 0.7f;
            var to = q.Pos - q.Fwd * 1.1f + Vector3.Up * 0.7f;
            t.Rope.Lay(from, to, 1f, Age, t.Alpha);
            if (on && t.Alpha >= 1f && _talentShotDir is not null) TalentShot("tether", (k.Pos + q.Pos) / 2);
            _tethers[k.Id] = t;
        }
    }

    // ---- events

    /// <summary>The talent events (JingleRally.Talents): returns true when <paramref name="e"/> was one of them.</summary>
    private bool OnTalentEvent(FrameEvent e, K? k)
    {
        var up = Vector3.Up;
        float v = e.V ?? 0;
        var q = Find(e.Q ?? -1);
        if (k is not null && e.K is "talent" or "tow" or "switch" or "shove" or "hugBump" or "slingshot") TalentShot(e.K == "talent" ? "talent" + (int)v : e.K, k.Pos);
        switch (e.K)
        {
            case "talent":
                if (k is null) return true;
                int tal = (int)v;
                if (Near(k.Pos, 70)) KartTalentFx.TalentSfx(tal);
                switch (tal)
                {
                    case 0: Fx.Sparks(k.Pos + up * 1.0f, Candy, 12, 4f, 0.22f, 0.5f); Fx.Sparks(k.Pos + up * 1.0f, Mg.Cream, 8, 3f, 0.18f, 0.5f); break;
                    case 1: Fx.Sparks(k.Pos + up * 1.8f, Love, 12, 2.5f, 0.22f, 0.7f); break;
                    case 2: Fx.Sparks(k.Pos - k.Fwd * 2f + up * 0.6f, Mg.IceLight, 12, 3f, 0.2f, 0.6f); break;
                    case 4: Fx.Puff(k.Pos + up * 1.0f, 2.2f, 9, SootGrey); break;
                }
                if (!Practice && (k.Place <= 3 || N <= 6) && tal is not (3 or 5))      // tow and switch get their own lines when they connect
                    Callout(I18n.T("mgScenes.rally.talentUse", ("a", k.Name), ("talent", Ui.TalentArt.Name(tal))), Ui.TalentArt.ColorOf(tal), k.Seat, Ui.Icons3D.Ref.Talent(tal));
                return true;
            case "tow":
                if (k is null) return true;
                _towThrown[k.Id] = Age;
                if (_tethers.TryGetValue(k.Id, out var tt)) tt.Rope.Shoot(Age);
                if (q is not null) Fx.Sparks(q.Pos + up * 0.9f, Mg.Gold, 8, 3f, 0.18f, 0.4f);
                if (Near(k.Pos, 70)) Mg.Sfx("trapdoor_clunk", -6, 1.15f, 0.15);
                if (q is not null && (k.Place <= 3 || q.Place <= 3 || N <= 6)) Callout(I18n.T("mgScenes.rally.tow", ("a", k.Name), ("b", q.Name)), Mg.Gold, k.Seat, Ui.Icons3D.Ref.Talent(3));
                return true;
            case "switch":
                if (k is null || q is null) return true;
                Fx.Sparks(k.Pos + up * 0.9f, Mg.Gold, 14, 4f, 0.22f, 0.5f); Fx.Sparks(q.Pos + up * 0.9f, Mg.Gold, 14, 4f, 0.22f, 0.5f);
                Fx.Puff(k.Pos + up * 0.6f, 1f, 5, new Color("FFF4D0")); Fx.Puff(q.Pos + up * 0.6f, 1f, 5, new Color("FFF4D0"));
                if (Near(k.Pos, 80) || Near(q.Pos, 80)) Mg.Sfx("steal_whoosh", -5, 0.8f, 0.2);
                if (k.Place <= 3 || q.Place <= 3 || N <= 6) Callout(I18n.T("mgScenes.rally.switch", ("a", k.Name), ("b", q.Name)), Mg.Gold, k.Seat, Ui.Icons3D.Ref.Talent(5));
                return true;
            case "shove":
                // Sugar Rush: P was shoved aside by Q; V = the closing speed
                if (k is null) return true;
                var at = q is not null ? (k.Pos + q.Pos) / 2 : k.Pos;
                Fx.Hit(at + up * 0.8f, 0.8f + Math.Min(v, 16) / 30f, 4);
                Fx.Sparks(at + up * 0.9f, Candy, 8, 4f, 0.18f, 0.4f);
                k.Bounce.Kick(-0.25f, Fx.Rand(-0.4f, 0.4f), Fx.Rand(-0.8f, 0.8f));
                if (Near(at, 70)) Mg.Sfx("bump_big", -5, 1.05f, 0.1);
                if (Near(at, 30)) Shake(0.2f);
                return true;
            case "hugBump":
                if (k is null || q is null) return true;
                {
                    var mid = (k.Pos + q.Pos) / 2 + up * 0.7f;
                    Fx.Puff(mid, 0.8f, 5, new Color("FFD6E2"));
                    Fx.Sparks(mid, Love, 6, 2.5f, 0.16f, 0.5f);
                    if (Near(mid, 70)) Mg.Sfx("boing", -7, 1.2f, 0.15);
                }
                k.Bounce.Kick(0f, 0f, Fx.Rand(-0.6f, 0.6f)); q.Bounce.Kick(0f, 0f, Fx.Rand(-0.6f, 0.6f));
                return true;
            case "slingshot":
                // the tow let go: the tower is flung forward
                if (k is null) return true;
                if (Near(k.Pos, 80))
                {
                    Mg.Sfx("dash_whoosh", -6, 1.2f, 0.15);
                    KartFireSmoke.Of(Fx).Backfire(k.Exhaust, -k.Fwd, k.Fwd * k.Speed);
                    Fx.Sparks(k.Pos + up * 0.6f, Mg.Gold, 10, 5f, 0.2f, 0.45f);
                    Fx.Puff(k.Pos - k.Fwd * 1.5f + up * 0.4f, 1f, 5, new Color("F2FBFF"));
                }
                return true;
        }
        return false;
    }
}
