using System;
using Godot;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Radial speed lines over a view that chases a boosting kart: a full-rect overlay under the HUD whose lines (speedlines.png, rendered in
/// Blender) rush out from the centre. Strong as the boost fires, a light lasting veil while it lasts, fading out as it ends; tinted a little
/// towards the boost source's colour. Hidden (not drawn) when idle.
/// </summary>
public sealed partial class RallySpeedLines : ColorRect
{
    private const string LinesPath = "res://assets/minigames/fx/speedlines.png";
    private static Texture2D? _lines;
    private static bool _tried;
    private readonly ShaderMaterial _mat;
    private readonly Random _rng = new();
    private double _stepAt;
    private float _amount;

    public static bool Available
    {
        get
        {
            if (!_tried) { _tried = true; if (ResourceLoader.Exists(LinesPath)) _lines = GD.Load<Texture2D>(LinesPath); }
            return _lines is not null;
        }
    }

    public RallySpeedLines()
    {
        Name = "SpeedLines";
        MouseFilter = MouseFilterEnum.Ignore;
        Color = Colors.White;
        _mat = new ShaderMaterial { Shader = GD.Load<Shader>("res://assets/minigames/shaders/rally_speedlines.gdshader") };
        _mat.SetShaderParameter("lines", _lines);
        Material = _mat;
        Visible = false;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
    }

    /// <summary>Per frame: <paramref name="on"/> while the followed kart boosts, <paramref name="since"/> seconds since it fired,
    /// <paramref name="off"/> seconds since it ended, <paramref name="gain"/> scales the whole look (the broadcast lens uses less).</summary>
    public void Drive(bool on, float since, float off, float power, Color tint, float gain, double now)
    {
        float a = on ? Mathf.Clamp(since / 0.06f, 0f, 1f) * (0.28f + 0.22f * Mathf.Clamp(1f - since / 0.45f, 0f, 1f) * power)
                     : off < 0.25f ? 0.28f * (1f - off / 0.25f) : 0f;       // the thin lines read over a busy picture at about twice the strip's proof strength
        _amount = a * gain;
        Visible = _amount > 0.004f;
        if (!Visible) return;
        if (now - _stepAt > 1.0 / 15)       // stepped re-rolls read as flickering wind, not a rotating disc
        {
            _stepAt = now;
            _mat.SetShaderParameter("spin", (float)_rng.NextDouble());
        }
        var sz = Size;
        _mat.SetShaderParameter("aspect", sz.Y > 1 ? sz.X / sz.Y : 1.7778f);
        _mat.SetShaderParameter("amount", _amount);
        _mat.SetShaderParameter("tint", new Vector3(tint.R, tint.G, tint.B));
    }
}
