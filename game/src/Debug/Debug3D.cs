using Godot;

namespace PartyElephant.Game.Debug;

/// <summary>Primitive meshes, materials, light and camera helpers for the debug minigame renderers.</summary>
public static class Debug3D
{
    public static StandardMaterial3D Mat(Color c, bool unshaded = false, float alpha = 1)
    {
        var m = new StandardMaterial3D { AlbedoColor = new Color(c, alpha) };
        if (unshaded) m.ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded;
        if (alpha < 1) m.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
        return m;
    }

    public static MeshInstance3D Box(Vector3 size, Color c) =>
        new() { Mesh = new BoxMesh { Size = size }, MaterialOverride = Mat(c) };

    public static MeshInstance3D Sphere(float r, Color c) =>
        new() { Mesh = new SphereMesh { Radius = r, Height = r * 2, RadialSegments = 24, Rings = 12 }, MaterialOverride = Mat(c) };

    public static MeshInstance3D Cylinder(float r, float h, Color c, float alpha = 1) =>
        new() { Mesh = new CylinderMesh { TopRadius = r, BottomRadius = r, Height = h, RadialSegments = 48 }, MaterialOverride = Mat(c, false, alpha) };

    public static Label3D Tag(string text, float size = 0.5f) => new()
    {
        Text = text,
        Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
        PixelSize = 0.01f * size,
        FontSize = 64,
        OutlineSize = 12,
        NoDepthTest = true,
        Modulate = Colors.White,
    };

    /// <summary>Sun + sky-ish environment under <paramref name="parent"/>.</summary>
    public static void Lights(Node3D parent, Color? bg = null)
    {
        var sun = new DirectionalLight3D { RotationDegrees = new Vector3(-55, -35, 0), LightEnergy = 1.1f, ShadowEnabled = true };
        parent.AddChild(sun);
        var env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color,
            BackgroundColor = bg ?? new Color(0.12f, 0.14f, 0.22f),
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color(0.55f, 0.55f, 0.65f),
            AmbientLightEnergy = 0.6f,
        };
        parent.AddChild(new WorldEnvironment { Environment = env });
    }
}
