using System;
using System.Collections.Generic;
using Godot;

namespace PartyElephant.Game.Minigames;

/// <summary>Semantic reactions of an avatar; the views only speak in these (plus the base locomotion clip).</summary>
public enum MgMood { Neutral, Effort, Nervous, Cheer, Shock, Dizzy, Sad, Victory }

/// <summary>
/// ADAPTER for avatars in the minigame scenes: the ONLY class here that touches the character scene. The views call
/// <see cref="Base"/> (looping locomotion: idle, run, glide, fall, hold), <see cref="SetMood"/> (lasting state) and
/// <see cref="React"/> (short reaction driven by a frame event). Today it maps moods onto the ten body clips of
/// the glb (win, lose, jump, hit) plus a shiver; when the shared <c>AvatarActor</c> (game/src/Characters, facial
/// expressions + gestures, ARCHITECTURE §6) is published, swap the internals of this class for it: no view changes.
/// One chibi avatar (game/assets/characters/&lt;id&gt;.glb) with the cel + ink-outline shaders applied and a simple
/// animation interface. Unknown avatar ids (bots) map to a deterministic real avatar. Falls back to a capsule in
/// the slot colour when the model cannot be loaded. The model faces +Z; <see cref="FaceTo"/> turns it.
/// </summary>
public partial class MgChibi : Node3D
{
    private static readonly Dictionary<string, PackedScene?> Scenes = new();
    private static Shader? _toon, _outline;

    public string AvatarId { get; private set; } = "";
    public bool Loaded { get; private set; }
    public string Current { get; private set; } = "";

    private AnimationPlayer? _anim;
    private ShaderMaterial? _mat, _outlineMat;
    private Node3D? _model;
    private float _rim, _tintA;
    private string? _baseClip;
    private float _baseSpeed = 1, _reactT;
    private MgMood _mood, _react;
    private bool _moodBody = true, _reactBody = true, _reactFresh;
    private double _t;

    /// <summary>The mood shown right now (a running reaction wins over the lasting mood).</summary>
    public MgMood Showing => _reactT > 0 ? _react : _mood;

    /// <summary>Looping locomotion under the moods: idle, run, glide, fall, hold.</summary>
    public void Base(string clip, float speed = 1f) { _baseClip = clip; _baseSpeed = speed; }

    /// <summary>Lasting mood (until changed). <paramref name="body"/> false = expression only, the base clip keeps playing.</summary>
    public void SetMood(MgMood mood, bool body = true) { _mood = mood; _moodBody = body; }

    /// <summary>Short reaction (frame event): overrides the lasting mood for <paramref name="seconds"/>.</summary>
    public void React(MgMood mood, float seconds, bool body = true)
    {
        _react = mood; _reactT = seconds; _reactBody = body; _reactFresh = true;
    }

    public override void _Process(double delta)
    {
        if (_baseClip is null) return;
        _t += delta;
        bool reacting = _reactT > 0;
        if (reacting) _reactT -= (float)delta;
        MgMood show = reacting ? _react : _mood;
        bool body = reacting ? _reactBody : _moodBody;
        string clip = _baseClip;
        float speed = _baseSpeed;
        bool oneShot = false;
        if (body)
            switch (show)
            {
                case MgMood.Victory: clip = "win"; speed = 1; break;
                case MgMood.Sad: clip = "lose"; speed = 1; break;
                case MgMood.Cheer: clip = "jump"; speed = 1.1f; oneShot = true; break;
                case MgMood.Shock: case MgMood.Dizzy: clip = "hit"; speed = 1; oneShot = true; break;
            }
        if (show == MgMood.Effort) speed *= 1.3f;
        if (show == MgMood.Nervous) speed *= 1.6f;
        Play(clip, speed, 0.12f, oneShot && _reactFresh);
        _reactFresh = false;
        if (_model is not null)
            _model.Position = show == MgMood.Nervous ? new Vector3(Mathf.Sin((float)_t * 47f) * 0.014f, 0, 0) : Vector3.Zero;
    }

    public static MgChibi Create(string? avatarId, int slot, float outlineMinPixels = 1.2f, int salt = 0)
    {
        var c = new MgChibi { AvatarId = Mg.ResolveAvatar(avatarId, salt) };
        c.Name = "Chibi_" + c.AvatarId;
        c.Build(slot, outlineMinPixels);
        return c;
    }

    private void Build(int slot, float minPixels)
    {
        try
        {
            if (!Scenes.TryGetValue(AvatarId, out var scene))
            {
                string path = $"res://assets/characters/{AvatarId}.glb";
                scene = ResourceLoader.Exists(path) ? ResourceLoader.Load<PackedScene>(path) : null;
                if (scene is null) Log.Warn("mg", $"character not found: {path}");
                Scenes[AvatarId] = scene;
            }
            if (scene is not null)
            {
                _model = scene.Instantiate<Node3D>();
                AddChild(_model);
                _anim = Find<AnimationPlayer>(_model);
                var mesh = Find<MeshInstance3D>(_model);
                if (mesh is not null)
                {
                    _toon ??= ResourceLoader.Load<Shader>("res://assets/characters/chibi_toon.gdshader");
                    _outline ??= ResourceLoader.Load<Shader>("res://assets/characters/chibi_outline.gdshader");
                    Texture2D? atlas = null;
                    var src = mesh.GetActiveMaterial(0);
                    if (src is BaseMaterial3D bm) atlas = bm.AlbedoTexture;
                    if (_toon is not null && atlas is not null)
                    {
                        _mat = new ShaderMaterial { Shader = _toon };
                        _mat.SetShaderParameter("atlas", atlas);
                        if (_outline is not null)
                        {
                            _outlineMat = new ShaderMaterial { Shader = _outline };
                            _outlineMat.SetShaderParameter("min_pixels", minPixels);
                            _outlineMat.SetShaderParameter("outline_color", Mg.Ink);
                            _mat.NextPass = _outlineMat;
                        }
                        mesh.SetSurfaceOverrideMaterial(0, _mat);
                    }
                    mesh.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
                    mesh.ExtraCullMargin = 1.5f;   // skinned poses (prone glide, falls) leave the rest-pose box
                }
                Loaded = true;
            }
        }
        catch (Exception e) { Log.Error("mg", $"character {AvatarId} failed", e); }
        if (!Loaded)
        {
            var mb = new MgMesh();
            mb.Capsule(0.22f, 0.7f, new Vector3(0, 0.35f, 0), Mg.SlotColor(slot));
            mb.Sphere(0.24f, new Vector3(0, 0.8f, 0), Mg.Cream);
            mb.Sphere(0.04f, new Vector3(-0.09f, 0.84f, 0.2f), Mg.Ink).Sphere(0.04f, new Vector3(0.09f, 0.84f, 0.2f), Mg.Ink);
            AddChild(mb.Instance(Mg.Toon(null, 0.012f), "Placeholder"));
        }
    }

    private static T? Find<T>(Node n) where T : class
    {
        if (n is T t) return t;
        foreach (var c in n.GetChildren()) if (Find<T>(c) is { } r) return r;
        return null;
    }

    /// <summary>Plays a clip (idle, run, jump, fall, win, lose, hit, glide, hold, wave) with a short blend.</summary>
    public void Play(string clip, float speed = 1f, float blend = 0.15f, bool restart = false)
    {
        if (_anim is null) return;
        if (Current == clip && !restart) { _anim.SpeedScale = speed; return; }
        if (!_anim.HasAnimation(clip)) { if (Current.Length == 0 && _anim.HasAnimation("idle")) clip = "idle"; else return; }
        Current = clip;
        _anim.SpeedScale = speed;
        if (restart) _anim.Stop();
        _anim.Play(clip, blend);
    }

    /// <summary>Random phase so 36 characters do not move in sync.</summary>
    public void Desync(float seed)
    {
        if (_anim is null || Current.Length == 0) return;
        var a = _anim.GetAnimation(Current);
        if (a is not null && a.Length > 0) _anim.Seek(seed % 1f * a.Length, true);
    }

    public bool IsPlaying => _anim?.IsPlaying() ?? false;

    /// <summary>White rim 0..1 (invulnerability blink).</summary>
    public void SetRim(float v)
    {
        if (_mat is null || Mathf.IsEqualApprox(v, _rim)) return;
        _rim = v;
        _mat.SetShaderParameter("rim_amount", v);
    }

    /// <summary>Flat colour mixed over the character (hit flash).</summary>
    public void SetTint(Color c, float amount)
    {
        if (_mat is null || (amount == 0 && _tintA == 0)) return;
        _tintA = amount;
        _mat.SetShaderParameter("player_tint", new Color(c.R, c.G, c.B, amount));
    }

    public void SetOutline(float minPixels, float width = 0.0065f)
    {
        _outlineMat?.SetShaderParameter("min_pixels", minPixels);
        _outlineMat?.SetShaderParameter("width", width);
    }

    /// <summary>Turns the model so its front (+Z) points along <paramref name="dir"/> (XZ).</summary>
    public void FaceTo(Vector3 dir, float lerp = 1f)
    {
        if (dir.X * dir.X + dir.Z * dir.Z < 1e-6f) return;
        float yaw = Mathf.Atan2(dir.X, dir.Z);
        Rotation = new Vector3(Rotation.X, Mathf.LerpAngle(Rotation.Y, yaw, lerp), Rotation.Z);
    }
}
