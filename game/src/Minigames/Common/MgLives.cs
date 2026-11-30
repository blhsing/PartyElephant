using Godot;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Lives left as a small row of hearts (Glide Academy), drawn in 2D on the minigame HUD and placed every frame BELOW a
/// 3D point (the glider), so the space above the avatar stays for the name tag alone. Lost lives show as faded
/// outlines; losing one gives the row a little punch.
/// </summary>
public partial class MgLives : Control
{
    public int Max { get; private set; } = 3;
    public int Lives { get; private set; } = 3;
    /// <summary>Heart radius in design pixels.</summary>
    public float HeartSize { get; set; } = 9;

    private float _punch;
    private Vector2 _pos;
    private bool _placed;

    public static MgLives Create(int max, float heartSize)
    {
        var l = new MgLives { Max = max, Lives = max, HeartSize = heartSize, MouseFilter = MouseFilterEnum.Ignore, Name = "Lives" };
        l.Size = l.Measure();
        l.PivotOffset = new Vector2(l.Size.X / 2, 0);
        return l;
    }

    private Vector2 Measure() => new(Max * HeartSize * 2.3f + 4, HeartSize * 2.4f);

    public void SetLives(int n)
    {
        if (n == Lives) return;
        if (n < Lives) _punch = 1;
        Lives = n;
        QueueRedraw();
    }

    /// <summary>Puts the row's top centre at the projected 3D point (pushed down by <paramref name="drop"/> pixels).</summary>
    public void Follow(Camera3D cam, Vector3 world, float drop = 0, double dt = 0.016, float smooth = 0)
    {
        if (cam.IsPositionBehind(world)) { Visible = false; return; }
        Vector2 vp = cam.GetViewport().GetVisibleRect().Size;
        Vector2 p = cam.UnprojectPosition(world);
        if (GetParent() is Control parent && vp.X > 0) p *= parent.Size / vp;
        p.Y += drop;
        if (!_placed || smooth <= 0) { _pos = p; _placed = true; }
        else _pos = _pos.Lerp(p, Mg.Damp(smooth, dt));
        Position = new Vector2(Mathf.Round(_pos.X - Size.X / 2), Mathf.Round(_pos.Y));
        if (!Visible) Visible = true;
    }

    public override void _Process(double delta)
    {
        if (_punch <= 0) return;
        _punch = Mathf.Max(0, _punch - (float)delta * 3f);
        float s = 1 + 0.5f * Mathf.Sin(_punch * Mathf.Pi);
        Scale = new Vector2(s, s);
    }

    public override void _Draw()
    {
        float step = HeartSize * 2.3f;
        float x0 = Size.X / 2 - step * (Max - 1) / 2;
        for (int i = 0; i < Max; i++)
        {
            var c = new Vector2(x0 + i * step, Size.Y / 2);
            bool on = i < Lives;
            MgNameTag.DrawMarker(this, 5, c, HeartSize, on ? Mg.Red : new Color(1, 1, 1, 0.35f), on ? Mg.Ink : new Color(Mg.Ink, 0.45f), 0);
        }
    }
}
