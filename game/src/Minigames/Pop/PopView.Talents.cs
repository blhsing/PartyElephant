using System.Collections.Generic;
using Godot;
using PartyElephant.Game.Pop;

namespace PartyElephant.Game.Minigames;

public partial class PopView
{
    // Tow Hook (an attack in Jingle Pop): while a kart's frame entry carries Tw (the hooked rival), a tether runs from its nose to that rival as it is
    // reeled in; it fades out over a fifth of a second when the hook lets go (met, timed out, or one of them went down). Pop's own textured rope and
    // iron hook (PopTether); the shared KartTether only while that art is missing.
    private readonly Dictionary<int, (Node3D Rope, float Alpha, int Target)> _tethers = new();
    private readonly Dictionary<int, double> _towThrown = new();

    private void TowThrown(int tower) => _towThrown[tower] = Age;

    private void UpdateTethers(double dt)
    {
        foreach (var k in _list)
        {
            int? tw = k.Has ? k.B.Tw : null;
            bool on = tw is { } tid && Find(tid) is { Has: true } && !ReplayShown && k.State is 0 or 1 or 2;
            if (!on && !_tethers.ContainsKey(k.Id)) continue;
            if (!_tethers.TryGetValue(k.Id, out var t))
            {
                Node3D rope = PopTether.Available ? new PopTether(PopLayers.Live) : new KartTether(PopLayers.Live);
                _world.AddChild(rope);
                if (_towThrown.TryGetValue(k.Id, out double at) && Age - at < 0.5) { if (rope is PopTether pt) pt.Shoot(Age); else ((KartTether)rope).Shoot(Age); }
                t = (rope, 0f, tw ?? -1);
            }
            if (on) t.Target = tw!.Value;
            t.Alpha = Mathf.MoveToward(t.Alpha, on ? 1f : 0f, (float)dt * (on ? 10f : 5f));
            var q = Find(t.Target);
            if (q is null || t.Alpha <= 0.01f) { t.Rope.QueueFree(); _tethers.Remove(k.Id); continue; }
            var from = k.Pos + k.Fwd * 1.2f + Vector3.Up * 0.65f;
            var to = q.Pos - q.Fwd * 0.2f + Vector3.Up * 0.75f;
            if (t.Rope is PopTether pr) pr.Lay(from, to, 1f, Age, t.Alpha); else ((KartTether)t.Rope).Lay(from, to, 1f, Age, t.Alpha);
            _tethers[k.Id] = t;
        }
    }
}
