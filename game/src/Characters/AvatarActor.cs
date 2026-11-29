using System;
using System.Collections.Generic;
using Godot;

namespace PartyElephant.Game.Characters;

/// <summary>
/// One chibi avatar in 3D with expressions, gestures and reactions. The shared component for every scene that shows
/// a player (docs/ARCHITECTURE.md §6, docs/DESIGN.md §7). Faces +Z, about 1 unit tall, origin between the feet.
/// <code>
/// var a = AvatarActor.Create(player.AvatarId);   // unknown / bot ids map to a stable real avatar
/// AddChild(a);
/// a.React(Situation.RoundWin);                    // expression + gesture, slightly randomised per avatar
/// a.SetExpression(Expression.Surprised, 0.8f);    // for 0.8 s, then back
/// a.PlayGesture(Gesture.Run, loop: true);         // locomotion: becomes the clip it returns to
/// </code>
/// Works without a server or session; safe when files are missing (placeholder body, baked neutral face).
/// </summary>
public partial class AvatarActor : Node3D
{
    private sealed record Choice(Expression Face, Gesture? Body, bool Loop = true, Gesture? After = null, float Hold = 0);

    private static readonly Dictionary<string, PackedScene?> Scenes = new();
    private static Shader? _toon, _outline;
    private static AnimationLibrary? _lib;
    private static bool _libTried;
    private static int _serial;

    private static readonly Dictionary<Gesture, string> Clips = new()
    {
        [Gesture.Idle] = "idle", [Gesture.Run] = "run", [Gesture.Jump] = "jump", [Gesture.Fall] = "fall", [Gesture.Hit] = "hit",
        [Gesture.Glide] = "glide", [Gesture.Hold] = "hold", [Gesture.Win] = "win", [Gesture.Lose] = "lose", [Gesture.Wave] = "wave",
        [Gesture.Cheer] = "cheer", [Gesture.Clap] = "clap", [Gesture.FistPump] = "fist_pump", [Gesture.VictoryDance] = "dance",
        [Gesture.Bow] = "bow", [Gesture.Slump] = "slump", [Gesture.HeadInHands] = "head_in_hands", [Gesture.EffortLean] = "effort",
        [Gesture.Fidget] = "fidget", [Gesture.ShockJump] = "shock", [Gesture.Sneak] = "sneak", [Gesture.RubHands] = "rub_hands",
        [Gesture.Pout] = "pout", [Gesture.DizzyWobble] = "dizzy", [Gesture.Think] = "think", [Gesture.Point] = "point",
        [Gesture.Taunt] = "taunt", [Gesture.IdleLook] = "idle2", [Gesture.IdleStretch] = "idle3", [Gesture.Sleepy] = "sleepy",
        [Gesture.Love] = "love", [Gesture.Cry] = "cry",
    };

    private static readonly Dictionary<Situation, Choice[]> Reactions = new()
    {
        [Situation.LobbyJoin] = [new(Expression.Happy, Gesture.Wave, false, Gesture.Idle, 2.6f), new(Expression.Cheering, Gesture.Wave, false, Gesture.Idle, 2.2f)],
        [Situation.Ready] = [new(Expression.Happy, Gesture.FistPump, false, Gesture.Idle, 2.0f), new(Expression.Cheering, Gesture.FistPump, false, Gesture.Idle, 1.6f)],
        [Situation.Waiting] = [new(Expression.Neutral, Gesture.Idle)],
        [Situation.Paused] = [new(Expression.Sleepy, Gesture.Sleepy), new(Expression.Neutral, Gesture.IdleLook), new(Expression.Sleepy, Gesture.Idle)],
        [Situation.Countdown] = [new(Expression.Focused, Gesture.Idle), new(Expression.Nervous, Gesture.Fidget), new(Expression.Happy, Gesture.Cheer, false, Gesture.Idle)],
        [Situation.Playing] = [new(Expression.Focused, null)],
        [Situation.PlayingHard] = [new(Expression.Effort, null, Hold: 1.2f)],
        [Situation.Hit] = [new(Expression.Surprised, Gesture.Hit, false, Hold: 0.9f), new(Expression.Dizzy, Gesture.Hit, false, Hold: 1.2f)],
        [Situation.Fall] = [new(Expression.Surprised, Gesture.Fall), new(Expression.Crying, Gesture.Fall)],
        [Situation.Stunned] = [new(Expression.Dizzy, Gesture.DizzyWobble)],
        [Situation.Eliminated] = [new(Expression.Disappointed, Gesture.Slump, false, Gesture.Lose), new(Expression.Crying, Gesture.Cry), new(Expression.Disappointed, Gesture.HeadInHands)],
        [Situation.RoundWin] = [new(Expression.Cheering, Gesture.Cheer), new(Expression.Laughing, Gesture.VictoryDance), new(Expression.Cheering, Gesture.Win)],
        [Situation.RoundGood] = [new(Expression.Happy, Gesture.Clap), new(Expression.Happy, Gesture.FistPump, false, Gesture.Idle)],
        [Situation.RoundBad] = [new(Expression.Disappointed, Gesture.Slump, false, Gesture.Lose), new(Expression.Pouty, Gesture.Pout)],
        [Situation.RankUp] = [new(Expression.Cheering, Gesture.FistPump, false, Gesture.Idle, 2.4f), new(Expression.Happy, Gesture.Cheer, false, Gesture.Idle, 2.4f)],
        [Situation.RankSame] = [new(Expression.Neutral, Gesture.Clap, false, Gesture.Idle), new(Expression.Happy, Gesture.IdleLook, false, Gesture.Idle)],
        [Situation.RankDown] = [new(Expression.Disappointed, Gesture.Slump, false, Gesture.Lose), new(Expression.Disappointed, Gesture.ShockJump, false, Gesture.Lose)],
        [Situation.PodiumFirst] = [new(Expression.Cheering, Gesture.VictoryDance), new(Expression.Laughing, Gesture.Cheer)],
        [Situation.PodiumRunnerUp] = [new(Expression.Happy, Gesture.Bow, false, Gesture.Wave), new(Expression.Happy, Gesture.Clap)],
        [Situation.PodiumOther] = [new(Expression.Happy, Gesture.Clap), new(Expression.Neutral, Gesture.Clap)],
        [Situation.PodiumLast] = [new(Expression.Crying, Gesture.Cry), new(Expression.Disappointed, Gesture.HeadInHands)],
        [Situation.WeMyTurn] = [new(Expression.Cheering, Gesture.FistPump, false, Gesture.Idle, 2.4f), new(Expression.Happy, Gesture.Cheer, false, Gesture.Idle, 2.4f)],
        [Situation.WeStealing] = [new(Expression.Smug, Gesture.RubHands), new(Expression.Smug, Gesture.Sneak)],
        [Situation.WeRobbed] = [new(Expression.Pouty, Gesture.Pout), new(Expression.Pouty, Gesture.ShockJump, false, Gesture.Pout)],
        [Situation.WeUnwrap] = [new(Expression.LoveStruck, Gesture.Love), new(Expression.Cheering, Gesture.Cheer)],
        [Situation.WeJumpInCountdown] = [new(Expression.Nervous, Gesture.Fidget), new(Expression.Focused, Gesture.Think)],
        [Situation.WeWatching] = [new(Expression.Neutral, Gesture.Idle), new(Expression.Happy, Gesture.IdleLook, false, Gesture.Idle, 3f)],
        [Situation.Taunt] = [new(Expression.Smug, Gesture.Taunt), new(Expression.Laughing, Gesture.Point, false, Gesture.Taunt)],
        [Situation.Thinking] = [new(Expression.Focused, Gesture.Think), new(Expression.Neutral, Gesture.Think)],
        [Situation.Applaud] = [new(Expression.Happy, Gesture.Clap)],
        [Situation.Bow] = [new(Expression.Happy, Gesture.Bow, false, Gesture.Idle, 1.6f)],
    };

    // ---- public state ----
    public string AvatarId { get; private set; } = "";
    /// <summary>True when the model was loaded (false: grey placeholder).</summary>
    public bool Loaded { get; private set; }
    /// <summary>The expression shown now.</summary>
    public Expression Expression { get; private set; } = Expression.Neutral;
    /// <summary>The looping clip a one-shot gesture returns to (default Idle). Set by PlayGesture(g, loop: true).</summary>
    public Gesture Ambient { get; private set; } = Gesture.Idle;
    /// <summary>The clip playing now.</summary>
    public Gesture CurrentGesture { get; private set; } = Gesture.Idle;
    /// <summary>Name of the clip playing now (idle, run, cheer, …).</summary>
    public string Current { get; private set; } = "";
    /// <summary>Random blinking (default on).</summary>
    public bool AutoBlink { get; set; } = true;
    /// <summary>While idle, now and then looks around or stretches (default on). Turn off in tight split-screen cells.</summary>
    public bool IdleVariety { get; set; } = true;
    /// <summary>Expressions pop their emote sticker above the head (default on).</summary>
    public bool ShowEmotes { get; set; } = true;
    /// <summary>Playback speed multiplier on top of the small per-avatar variation.</summary>
    public float SpeedScale { get => _speed; set { _speed = value; if (_anim is not null) _anim.SpeedScale = _speed * _jitter; } }
    public AnimationPlayer? Player => _anim;
    public Skeleton3D? Skeleton => _skel;
    public AvatarFaces.Info? Info { get; private set; }
    public bool IsPlaying => _anim?.IsPlaying() ?? false;

    private Node3D? _model;
    private AnimationPlayer? _anim;
    private Skeleton3D? _skel;
    private MeshInstance3D? _mesh;
    private ShaderMaterial? _mat, _outlineMat;
    private int _headBone = -1;
    private float _speed = 1f, _jitter = 1f, _rim, _tintA;
    private float _outlineMinPx = 1.2f, _outlineWidth = 0.0065f;
    private Random _rng = new();
    private Expression _baseExpr = Expression.Neutral;
    private double _exprLeft, _oneShotLeft, _blinkIn = 2, _blinkLeft, _idleIn = 8, _reactIn = -1;
    private bool _blink, _faceOn;
    private Choice? _pending;
    private Gesture? _after;
    private Sprite3D? _emote;
    private double _emoteT, _emoteDur;
    private readonly Dictionary<string, BoneAttachment3D> _attach = new();

    /// <summary>Creates and loads an avatar. Unknown ids (null, "bot:3") map to a stable real avatar.</summary>
    public static AvatarActor Create(string? avatarId, int salt = 0)
    {
        var a = new AvatarActor();
        a.Load(avatarId, salt);
        return a;
    }

    /// <summary>Same rule as <see cref="AvatarFaces.Resolve"/>.</summary>
    public static string Resolve(string? avatarId, int salt = 0) => AvatarFaces.Resolve(avatarId, salt);

    /// <summary>Loads (or replaces) the avatar model. Keeps expression, ambient clip and render settings.</summary>
    public void Load(string? avatarId, int salt = 0)
    {
        string id = AvatarFaces.Resolve(avatarId, salt);
        if (id == AvatarId && _model is not null) return;
        AvatarId = id;
        Info = AvatarFaces.Get(id);
        Name = "Avatar_" + id + "_" + (++_serial);
        int seed = id.GetHashCode(StringComparison.Ordinal) * 31 + _serial * 7919;
        _rng = new Random(seed);
        _jitter = 0.94f + (float)_rng.NextDouble() * 0.12f;
        _blinkIn = 0.6 + _rng.NextDouble() * 4;
        _idleIn = 5 + _rng.NextDouble() * 9;
        foreach (var b in _attach.Values) b.GetParent()?.RemoveChild(b);
        if (_model is not null) { RemoveChild(_model); _model.QueueFree(); _model = null; }
        _anim = null; _skel = null; _mesh = null; _mat = null; _outlineMat = null; _faceOn = false; Loaded = false;
        try { Build(id); }
        catch (Exception e) { Log.Error("avatar", $"avatar {id} failed", e); }
        if (!Loaded && _model is null) BuildPlaceholder();
        foreach (var (bone, b) in _attach)
            if (_skel is not null) { _skel.AddChild(b); b.BoneName = bone; }
        Current = "";
        PlayClip(Clips[Ambient], 0);
        Desync((float)_rng.NextDouble());
        ApplyFace();
    }

    private void Build(string id)
    {
        if (!Scenes.TryGetValue(id, out var scene))
        {
            string path = AvatarFaces.Dir + id + ".glb";
            scene = ResourceLoader.Exists(path) ? ResourceLoader.Load<PackedScene>(path) : null;
            if (scene is null) Log.Warn("avatar", "character not found: " + path);
            Scenes[id] = scene;
        }
        if (scene is null) return;
        _model = scene.Instantiate<Node3D>();
        AddChild(_model);
        _anim = Find<AnimationPlayer>(_model);
        _skel = Find<Skeleton3D>(_model);
        _mesh = Find<MeshInstance3D>(_model);
        _headBone = _skel?.FindBone("head") ?? -1;
        if (_mesh is not null)
        {
            _toon ??= ResourceLoader.Load<Shader>(AvatarFaces.Dir + "chibi_toon.gdshader");
            _outline ??= ResourceLoader.Load<Shader>(AvatarFaces.Dir + "chibi_outline.gdshader");
            var atlas = (_mesh.GetActiveMaterial(0) as BaseMaterial3D)?.AlbedoTexture;
            if (_toon is not null && atlas is not null)
            {
                _mat = new ShaderMaterial { Shader = _toon };
                _mat.SetShaderParameter("atlas", atlas);
                if (_outline is not null)
                {
                    _outlineMat = new ShaderMaterial { Shader = _outline };
                    _outlineMat.SetShaderParameter("min_pixels", _outlineMinPx);
                    _outlineMat.SetShaderParameter("width", _outlineWidth);
                    _mat.NextPass = _outlineMat;
                }
                var face = AvatarFaces.Available ? AvatarFaces.FaceTexture(id) : null;
                var shared = face is not null ? AvatarFaces.SharedTexture : null;
                if (face is not null && shared is not null)
                {
                    _mat.SetShaderParameter("face_tex", face);
                    _mat.SetShaderParameter("face_shared", shared);
                    _mat.SetShaderParameter("face_tex_size", AvatarFaces.FaceSize);
                    _mat.SetShaderParameter("face_shared_size", AvatarFaces.SharedSize);
                    _mat.SetShaderParameter("face_on", true);
                    _faceOn = true;
                }
                if (_rim > 0) _mat.SetShaderParameter("rim_amount", _rim);
                _mesh.SetSurfaceOverrideMaterial(0, _mat);
            }
            _mesh.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            _mesh.ExtraCullMargin = 1.5f;      // skinned poses (prone glide, falls) leave the rest-pose box
        }
        if (_anim is not null && Library() is { } lib)
        {
            if (_anim.HasAnimationLibrary("")) _anim.RemoveAnimationLibrary("");
            _anim.AddAnimationLibrary("", lib);
        }
        if (_anim is not null) _anim.SpeedScale = _speed * _jitter;
        Loaded = true;
    }

    private void BuildPlaceholder()
    {
        var root = new Node3D { Name = "Placeholder" };
        var m = new StandardMaterial3D { AlbedoColor = new Color(0.72f, 0.74f, 0.82f), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
        root.AddChild(new MeshInstance3D { Mesh = new CapsuleMesh { Radius = 0.2f, Height = 0.62f }, Position = new Vector3(0, 0.31f, 0), MaterialOverride = m });
        root.AddChild(new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.23f, Height = 0.46f }, Position = new Vector3(0, 0.76f, 0), MaterialOverride = m });
        _model = root;
        AddChild(root);
    }

    /// <summary>The shared animation library (base clips + gestures) of res://assets/characters/anim_lib.glb.</summary>
    private static AnimationLibrary? Library()
    {
        if (_libTried) return _lib;
        _libTried = true;
        try
        {
            string path = AvatarFaces.Dir + "anim_lib.glb";
            if (!ResourceLoader.Exists(path)) { Log.Warn("avatar", "missing " + path + " (gestures unavailable)"); return null; }
            var inst = ResourceLoader.Load<PackedScene>(path)?.Instantiate();
            if (inst is null) return null;
            var ap = Find<AnimationPlayer>(inst);
            if (ap is not null && ap.HasAnimationLibrary("")) _lib = ap.GetAnimationLibrary("");
            inst.Free();
            if (_lib is null) Log.Warn("avatar", "anim_lib.glb has no animation library");
        }
        catch (Exception e) { Log.Error("avatar", "anim_lib.glb failed", e); }
        return _lib;
    }

    private static T? Find<T>(Node n) where T : class
    {
        if (n is T t) return t;
        foreach (var c in n.GetChildren()) if (Find<T>(c) is { } r) return r;
        return null;
    }

    // ---------------------------------------------------------------------------------------------- expressions

    /// <summary>Shows an expression. <paramref name="holdSeconds"/> 0 = until changed; &gt; 0 = for that long, then
    /// back to the last lasting expression.</summary>
    public void SetExpression(Expression e, float holdSeconds = 0)
    {
        if (holdSeconds <= 0) { _baseExpr = e; _exprLeft = 0; }
        else _exprLeft = holdSeconds;
        ShowExpression(e);
    }

    private void ShowExpression(Expression e)
    {
        bool changed = e != Expression;
        Expression = e;
        _blink = false; _blinkLeft = 0;
        ApplyFace();
        if (changed && ShowEmotes && AvatarFaces.EmoteOf(AvatarFaces.LookOf(e).Emote) is { } em) ShowEmote(em);
    }

    private void ApplyFace()
    {
        if (_mat is null || !_faceOn || Info is null) return;
        var look = AvatarFaces.LookOf(Expression);
        string eyes = _blink && AvatarFaces.CanBlink(look.Eyes) ? "closed" : look.Eyes;
        _mat.SetShaderParameter("eyes_cell", AvatarFaces.EyesCell(eyes));
        _mat.SetShaderParameter("over_cell", Info.Over ? AvatarFaces.OverCell : new Vector2(-1, -1));
        var b = AvatarFaces.BrowCell(look.Brows ?? Info.Brow);
        _mat.SetShaderParameter("brow_cell", new Vector3(b.X, b.Y, Info.BrowTop - look.BrowDy * AvatarFaces.PxPerDegree));
        _mat.SetShaderParameter("mouth_cell", AvatarFaces.MouthCell(look.Mouth ?? Info.Mouth));
        _mat.SetShaderParameter("fx_cell", AvatarFaces.FxCell(look.Fx));
    }

    /// <summary>Pops an emote sticker above the head for a moment.</summary>
    public void ShowEmote(Emote e, float seconds = 1.6f)
    {
        var tex = AvatarFaces.EmoteTexture(e);
        if (tex is null) return;
        if (_emote is null)
        {
            _emote = new Sprite3D
            {
                Name = "Emote", Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, Shaded = false, PixelSize = 0.0011f,
                TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmaps, DoubleSided = false,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, RenderPriority = 2,
            };
            AddChild(_emote);
        }
        _emote.Texture = tex;
        _emote.Visible = true;
        _emoteT = 0;
        _emoteDur = Math.Max(0.4, seconds);
        PlaceEmote(0);
    }

    private void PlaceEmote(double t)
    {
        if (_emote is null) return;
        Vector3 head = new(0, 0.76f, 0);
        if (_skel is not null && _headBone >= 0 && IsInsideTree() && _skel.IsInsideTree())
        {
            var g = _skel.GlobalTransform * _skel.GetBoneGlobalPose(_headBone);
            head = ToLocal(g.Origin) + new Vector3(0, 0.24f, 0);
        }
        float pop = t < 0.16 ? Mathf.Lerp(0.2f, 1.18f, (float)(t / 0.16)) : t < 0.26 ? Mathf.Lerp(1.18f, 1f, (float)((t - 0.16) / 0.1)) : 1f;
        float fade = (float)Math.Clamp((_emoteDur - t) / 0.25, 0, 1);
        _emote.Position = head + new Vector3(0.22f, 0.30f + 0.02f * Mathf.Sin((float)t * 6f), 0.12f);
        _emote.Scale = Vector3.One * pop;
        _emote.Modulate = new Color(1, 1, 1, fade);
    }

    // ---------------------------------------------------------------------------------------------- gestures

    /// <summary>Plays a body clip. <paramref name="loop"/> true: it becomes the ambient clip and keeps looping (use
    /// for locomotion and lasting moods). false: plays once (looping clips: about 1.6 s) and returns to the ambient
    /// clip.</summary>
    public void PlayGesture(Gesture g, bool loop = false) => PlayGesture(g, loop, null);

    private void PlayGesture(Gesture g, bool loop, Gesture? after)
    {
        _after = null;
        if (loop)
        {
            Ambient = g;
            _oneShotLeft = 0;
            CurrentGesture = g;
            PlayClip(Clips[g], 0.18f);
            return;
        }
        if (after is { } a) Ambient = a;
        if (_anim is null || !_anim.HasAnimation(Clips[g])) { CurrentGesture = Ambient; PlayClip(Clips[Ambient], 0.18f); return; }
        var anim = _anim.GetAnimation(Clips[g]);
        double len = Math.Max(0.1, anim.Length);
        double total = anim.LoopMode == Godot.Animation.LoopModeEnum.None ? len : len * Math.Ceiling(1.6 / len);
        CurrentGesture = g;
        PlayClip(Clips[g], 0.12f, restart: true);
        _oneShotLeft = total / Math.Max(0.05, _speed * _jitter) - 0.12;
    }

    /// <summary>Plays a clip by name (idle, run, jump, fall, win, lose, hit, glide, hold, wave, cheer, …) without
    /// touching the ambient clip. For code ported from the old per-scene helpers; prefer PlayGesture.</summary>
    public void Play(string clip, float speed = 1f, float blend = 0.15f, bool restart = false)
    {
        SpeedScale = speed;
        _oneShotLeft = 0;
        foreach (var (g, name) in Clips) if (name == clip) { CurrentGesture = g; if (_anim?.GetAnimation(clip)?.LoopMode != Godot.Animation.LoopModeEnum.None) Ambient = g; break; }
        PlayClip(clip, blend, restart);
    }

    private void PlayClip(string clip, float blend, bool restart = false)
    {
        if (_anim is null) return;
        if (!_anim.HasAnimation(clip)) { if (!_anim.HasAnimation("idle")) return; clip = "idle"; }
        if (Current == clip && !restart && _anim.IsPlaying()) return;
        Current = clip;
        if (restart) _anim.Stop();
        _anim.Play(clip, blend);
    }

    /// <summary>Shifts the current clip's phase (0..1) so a row of avatars does not move in lockstep. Load() already
    /// does this randomly; call it to control the phase yourself.</summary>
    public void Desync(float phase01)
    {
        if (_anim is null || Current.Length == 0 || !_anim.HasAnimation(Current)) return;
        var a = _anim.GetAnimation(Current);
        if (a.Length > 0) _anim.Seek(Mathf.PosMod(phase01, 1f) * a.Length, true);
    }

    // ---------------------------------------------------------------------------------------------- reactions

    /// <summary>Reacts to a game situation with a fitting expression and gesture. Each avatar picks among a few
    /// variants and starts after a tiny random delay, so a crowd does not move in sync.</summary>
    public void React(Situation s)
    {
        if (!Reactions.TryGetValue(s, out var list) || list.Length == 0) return;
        _pending = list[_rng.Next(list.Length)];
        _reactIn = s is Situation.Hit or Situation.Fall or Situation.Playing or Situation.PlayingHard ? 0 : _rng.NextDouble() * 0.28;
        if (_reactIn <= 0) RunPending();
    }

    private void RunPending()
    {
        var c = _pending;
        _pending = null; _reactIn = -1;
        if (c is null) return;
        SetExpression(c.Face, c.Hold);
        if (c.Body is { } g) PlayGesture(g, c.Loop, c.After);
        else if (c.Face == Expression.Effort && Ambient == Gesture.Idle) PlayGesture(Gesture.EffortLean, false, null);
    }

    // ---------------------------------------------------------------------------------------------- rendering knobs

    /// <summary>White rim 0..1 (invulnerability blink, highlight).</summary>
    public void SetRim(float v)
    {
        if (Mathf.IsEqualApprox(v, _rim)) return;
        _rim = v;
        _mat?.SetShaderParameter("rim_amount", v);
    }

    /// <summary>Flat colour mixed over the character (hit flash); amount 0 removes it.</summary>
    public void SetTint(Color c, float amount)
    {
        if (_mat is null || (amount == 0 && _tintA == 0)) return;
        _tintA = amount;
        _mat.SetShaderParameter("player_tint", new Color(c.R, c.G, c.B, amount));
    }

    /// <summary>Ink outline: minimum width in screen pixels (raise it when characters are small) and model width.</summary>
    public void SetOutline(float minPixels, float width = 0.0065f)
    {
        _outlineMinPx = minPixels; _outlineWidth = width;
        _outlineMat?.SetShaderParameter("min_pixels", minPixels);
        _outlineMat?.SetShaderParameter("width", width);
    }

    public void SetOutlineColor(Color c) => _outlineMat?.SetShaderParameter("outline_color", c);

    /// <summary>Turns the model so its front (+Z) points along <paramref name="dir"/> (XZ plane).</summary>
    public void FaceTo(Vector3 dir, float lerp = 1f)
    {
        if (dir.X * dir.X + dir.Z * dir.Z < 1e-6f) return;
        float yaw = Mathf.Atan2(dir.X, dir.Z);
        Rotation = new Vector3(Rotation.X, Mathf.LerpAngle(Rotation.Y, yaw, lerp), Rotation.Z);
    }

    /// <summary>A node that follows a bone (hand_L, hand_R, head, chest, …): add props to it. Survives Load().</summary>
    public Node3D? Attachment(string bone)
    {
        if (_attach.TryGetValue(bone, out var b)) return b;
        b = new BoneAttachment3D { Name = "Attach_" + bone };
        _attach[bone] = b;
        if (_skel is not null) { _skel.AddChild(b); b.BoneName = bone; }
        return b;
    }

    // ---------------------------------------------------------------------------------------------- per frame

    public override void _Process(double delta)
    {
        if (_reactIn > 0 && (_reactIn -= delta) <= 0) RunPending();
        if (_exprLeft > 0 && (_exprLeft -= delta) <= 0 && Expression != _baseExpr) ShowExpression(_baseExpr);
        if (_oneShotLeft > 0 && (_oneShotLeft -= delta) <= 0)
        {
            CurrentGesture = Ambient;
            PlayClip(Clips[Ambient], 0.2f);
        }
        if (AutoBlink && _faceOn)
        {
            if (_blinkLeft > 0)
            {
                if ((_blinkLeft -= delta) <= 0) { _blink = false; ApplyFace(); }
            }
            else if ((_blinkIn -= delta) <= 0)
            {
                _blinkIn = _rng.NextDouble() < 0.18 ? 0.22 : 2.2 + _rng.NextDouble() * 3.6;     // sometimes a double blink
                _blink = true; _blinkLeft = 0.11;
                ApplyFace();
            }
        }
        if (IdleVariety && Ambient == Gesture.Idle && _oneShotLeft <= 0 && (_idleIn -= delta) <= 0)
        {
            _idleIn = 7 + _rng.NextDouble() * 10;
            PlayGesture(_rng.Next(3) == 0 ? Gesture.IdleStretch : Gesture.IdleLook, false, null);
        }
        if (_emote is not null && _emote.Visible)
        {
            _emoteT += delta;
            if (_emoteT >= _emoteDur) _emote.Visible = false; else PlaceEmote(_emoteT);
        }
    }
}
