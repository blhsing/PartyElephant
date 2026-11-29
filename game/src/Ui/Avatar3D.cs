using System.Collections.Generic;
using Godot;

namespace PartyElephant.Game.Ui;

/// <summary>
/// One chibi avatar in 3D (game/assets/characters/&lt;id&gt;.glb) with the toon + outline shaders of docs/DESIGN.md §7.
/// Faces +Z, about 1 unit tall, origin between the feet. <see cref="Play"/> an animation: idle, run, fall, win, lose,
/// glide, hold, wave (loops) or jump, hit (once, then back to idle).
/// </summary>
public partial class Avatar3D : Node3D
{
    private AnimationPlayer? _anim;
    private readonly List<ShaderMaterial> _mats = new();
    public string AvatarId { get; }
    public bool Loaded { get; private set; }

    public Avatar3D(string avatarId, string animation = "idle")
    {
        AvatarId = Kit.AvatarId(avatarId);
        avatarId = AvatarId;
        string path = $"res://assets/characters/{avatarId}.glb";
        if (!ResourceLoader.Exists(path)) { Log.Warn("ui", "missing avatar " + path); return; }
        var scene = ResourceLoader.Load<PackedScene>(path);
        if (scene?.Instantiate() is not Node3D inst) return;
        AddChild(inst);
        var toon = ResourceLoader.Load<Shader>("res://assets/characters/chibi_toon.gdshader");
        var outline = ResourceLoader.Load<Shader>("res://assets/characters/chibi_outline.gdshader");
        foreach (var n in inst.FindChildren("*", "MeshInstance3D", true, false))
        {
            if (n is not MeshInstance3D mi || mi.Mesh is null) continue;
            for (int i = 0; i < mi.Mesh.GetSurfaceCount(); i++)
            {
                var tex = (mi.GetActiveMaterial(i) as BaseMaterial3D)?.AlbedoTexture;
                if (toon is null || tex is null) continue;
                var m = new ShaderMaterial { Shader = toon };
                m.SetShaderParameter("atlas", tex);
                if (outline is not null) m.NextPass = new ShaderMaterial { Shader = outline };
                mi.SetSurfaceOverrideMaterial(i, m);
                _mats.Add(m);
            }
        }
        _anim = inst.FindChild("AnimationPlayer", true, false) as AnimationPlayer;
        Loaded = true;
        Play(animation);
    }

    public Avatar3D() : this("f-cute-01") { }

    public void Play(string animation, bool thenIdle = false)
    {
        if (_anim is null) return;
        if (!_anim.HasAnimation(animation)) animation = _anim.HasAnimation("idle") ? "idle" : "";
        if (animation.Length == 0) return;
        _anim.Play(animation, 0.15);
        if (thenIdle && _anim.HasAnimation("idle")) _anim.Queue("idle");
    }

    /// <summary>Offsets the animation so a row of avatars does not move in lockstep.</summary>
    public void Desync(float seconds)
    {
        if (_anim is not null && _anim.IsPlaying()) _anim.Advance(seconds);
    }

    public void Rim(float amount)
    {
        foreach (var m in _mats) m.SetShaderParameter("rim_amount", amount);
    }

    public void OutlinePixels(float minPixels)
    {
        foreach (var m in _mats) (m.NextPass as ShaderMaterial)?.SetShaderParameter("min_pixels", minPixels);
    }
}
