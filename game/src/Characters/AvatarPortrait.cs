using Godot;

namespace PartyElephant.Game.Characters;

/// <summary>
/// 2D helper: a live avatar (head or full body) rendered into its own little viewport, for rosters, result rows,
/// the podium HUD and the gift gallery. It owns an <see cref="AvatarActor"/>, so expressions, gestures and reactions
/// work exactly as in 3D:
/// <code>
/// var p = AvatarPortrait.Create(player.AvatarId, 160);      // 160 px square head shot, transparent background
/// row.AddChild(p);
/// p.Actor.React(Situation.RankUp);
/// </code>
/// <see cref="Live"/> false renders only when something changes (cheap for 36 tiles); true animates every frame.
/// For a plain still image use the pre-rendered res://assets/characters/portraits/&lt;id&gt;.webp instead.
/// </summary>
public partial class AvatarPortrait : Control
{
    private SubViewport _vp = null!;
    private TextureRect _rect = null!;
    private Camera3D _cam = null!;
    private bool _live = true, _fullBody;
    private int _pixels = 192;
    private double _stillFor;
    private Expression _lastExpr;
    private string _lastClip = "";

    /// <summary>The avatar inside: call SetExpression / PlayGesture / React on it.</summary>
    public AvatarActor Actor { get; private set; } = null!;

    /// <summary>true (default): animated every frame. false: re-rendered for a moment whenever the expression or
    /// gesture changes, otherwise a still picture (blinking and idle motion stop).</summary>
    public bool Live
    {
        get => _live;
        set { _live = value; if (_vp is not null) _vp.RenderTargetUpdateMode = value ? SubViewport.UpdateMode.Always : SubViewport.UpdateMode.Once; }
    }

    /// <summary>false: head and shoulders (square). true: whole figure (3:4).</summary>
    public bool FullBody { get => _fullBody; set { _fullBody = value; Frame(); } }

    public static AvatarPortrait Create(string? avatarId, int pixels = 192, bool fullBody = false, bool live = true)
    {
        var p = new AvatarPortrait { _pixels = pixels, _fullBody = fullBody, _live = live };
        p.Build(avatarId);
        return p;
    }

    public AvatarPortrait() { }

    private void Build(string? avatarId)
    {
        MouseFilter = MouseFilterEnum.Ignore;
        var size = _fullBody ? new Vector2I(_pixels * 3 / 4, _pixels) : new Vector2I(_pixels, _pixels);
        CustomMinimumSize = size;
        _vp = new SubViewport
        {
            Size = size.Y * 2 > 1024 ? size : size * 2,      // supersampled for clean ink lines
            TransparentBg = true, OwnWorld3D = true, Msaa3D = Viewport.Msaa.Msaa4X, HandleInputLocally = false,
            RenderTargetUpdateMode = _live ? SubViewport.UpdateMode.Always : SubViewport.UpdateMode.Once,
        };
        AddChild(_vp);
        Actor = AvatarActor.Create(avatarId);
        Actor.SetOutline(1.6f);
        _vp.AddChild(Actor);
        _cam = new Camera3D { Fov = 13.7f, Near = 0.5f, Far = 30f, Current = true };
        _vp.AddChild(_cam);
        Frame();
        _rect = new TextureRect
        {
            Texture = _vp.GetTexture(), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, MouseFilter = MouseFilterEnum.Ignore,
            TextureFilter = TextureFilterEnum.Linear,
        };
        _rect.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(_rect);
    }

    /// <summary>Replaces the avatar (avatar picker preview).</summary>
    public void Load(string? avatarId)
    {
        if (Actor is null) { Build(avatarId); return; }
        Actor.Load(avatarId);
        Refresh();
    }

    /// <summary>Forces a new picture when <see cref="Live"/> is off.</summary>
    public void Refresh(double seconds = 0.5) => _stillFor = seconds;

    private void Frame()
    {
        if (_cam is null) return;
        Vector3 target = _fullBody ? new Vector3(0, 0.50f, 0) : new Vector3(0, 0.765f, 0);
        float az = Mathf.DegToRad(_fullBody ? 16 : 14), el = Mathf.DegToRad(_fullBody ? 6 : 4), dist = _fullBody ? 5.4f : 3.6f;
        var pos = target + new Vector3(Mathf.Sin(az) * Mathf.Cos(el), Mathf.Sin(el), Mathf.Cos(az) * Mathf.Cos(el)) * dist;
        _cam.Transform = new Transform3D(Basis.LookingAt(target - pos, Vector3.Up), pos);
        _cam.Fov = 13.7f;
    }

    public override void _Ready()
    {
        if (Actor is null) Build(null);
    }

    public override void _Process(double delta)
    {
        if (_live || Actor is null) return;
        if (Actor.Expression != _lastExpr || Actor.Current != _lastClip)
        {
            _lastExpr = Actor.Expression; _lastClip = Actor.Current;
            _stillFor = 0.6;
        }
        if (_stillFor > 0)
        {
            _stillFor -= delta;
            _vp.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
        }
    }
}
