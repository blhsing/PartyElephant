using Godot;

namespace PartyElephant.Game.Ui;

/// <summary>
/// The TV background of docs/DESIGN.md §4: Midnight → Twilight gradient with bokeh lights and a faint wrapping-paper
/// pattern (shader), three parallax layers of falling snow, and optionally the pine garland along the top and a snow
/// drift along the bottom. <see cref="Alpha"/> below 1 makes it a tinted overlay for use over a minigame.
/// </summary>
public partial class Backdrop : Control
{
    private readonly ColorRect _rect = new();
    private readonly ShaderMaterial _mat = new();
    private readonly CpuParticles2D[] _snow = new CpuParticles2D[3];
    private static Texture2D? _flake;
    public Garland? Garland { get; private set; }
    public Snowdrift? Drift { get; private set; }

    public Backdrop(bool garland = true, bool drift = true, float alpha = 1f, bool snow = true)
    {
        MouseFilter = MouseFilterEnum.Ignore;
        this.Full();
        _mat.Shader = Kit.Shader("backdrop");
        _mat.SetShaderParameter("alpha", alpha);
        _rect.Material = _mat;
        _rect.MouseFilter = MouseFilterEnum.Ignore;
        _rect.Full();
        AddChild(_rect);
        if (snow)
            for (int i = 0; i < 3; i++)
            {
                var p = new CpuParticles2D
                {
                    Amount = 22 + i * 8, Texture = Flake(), Direction = new Vector2(0.12f, 1), Spread = 12, Gravity = Vector2.Zero,
                    InitialVelocityMin = 38 + i * 34, InitialVelocityMax = 60 + i * 44,
                    ScaleAmountMin = 0.16f + i * 0.14f, ScaleAmountMax = 0.3f + i * 0.2f,
                    EmissionShape = CpuParticles2D.EmissionShapeEnum.Rectangle,
                    Color = new Color(1, 1, 1, 0.45f + i * 0.2f),
                    AngularVelocityMin = -40, AngularVelocityMax = 40,
                };
                _snow[i] = p;
                AddChild(p);
            }
        if (drift) { Drift = new Snowdrift(); AddChild(Drift); }
        if (garland) { Garland = new Garland(); AddChild(Garland); }
    }

    public Backdrop() : this(true, true) { }

    public void Glow(Color c, float amount) => _mat.SetShaderParameter("glow", new Color(c, amount));
    public void Colors(Color top, Color bottom) { _mat.SetShaderParameter("top", top); _mat.SetShaderParameter("bottom", bottom); }

    public override void _Notification(int what)
    {
        if (what != NotificationResized && what != NotificationReady) return;
        _mat.SetShaderParameter("size", Size);
        for (int i = 0; i < 3; i++)
        {
            var p = _snow[i];
            if (p is null) continue;
            p.Position = new Vector2(Size.X / 2, -30);
            p.EmissionRectExtents = new Vector2(Size.X / 2 + 80, 8);
            double life = (Size.Y + 80) / (p.InitialVelocityMin * 0.95);
            p.Lifetime = life;
            p.Preprocess = life;
        }
    }

    private static Texture2D Flake()
    {
        if (_flake is not null) return _flake;
        const int n = 48;
        var img = Image.CreateEmpty(n, n, false, Image.Format.Rgba8);
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float d = new Vector2(x - n / 2f + 0.5f, y - n / 2f + 0.5f).Length() / (n / 2f);
                img.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp((1 - d) * 2.2f, 0, 1)));
            }
        return _flake = ImageTexture.CreateFromImage(img);
    }
}
