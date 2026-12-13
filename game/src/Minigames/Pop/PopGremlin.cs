using System;
using Godot;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// The gremlin form of a knocked-out player (docs/POP.md "Knock-out"): a small clockwork tin toy in the player's slot colour with big ears, glowing
/// yellow eyes, a toothy grin, a brass winding key turning on its back, little wheels. States: 7 running (key spins), 8 out (slumped, eyes dark, key
/// still), 9 wound down (key crawls, eyes dim, wobbles). About 0.8 m tall, origin on the ground at the centre, front toward -Z.
/// </summary>
public sealed partial class PopGremlinVisual : Node3D
{
    private static ArrayMesh? _body, _keyMesh;
    private readonly MeshInstance3D _bodyMi, _key;
    private readonly StandardMaterial3D _eyeMat;
    private readonly Node3D _head;
    private float _keyAngle;
    private double _wobble;

    public PopGremlinVisual(Color slotColor, Color slotColor2, int pattern, uint layer)
    {
        Name = "Gremlin";
        _bodyMi = new MeshInstance3D { Name = "Tin", Mesh = BodyMesh(), MaterialOverride = Mg.Mat("pop_kart"), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        _bodyMi.SetInstanceShaderParameter("color", slotColor);
        _bodyMi.SetInstanceShaderParameter("color2", slotColor2);
        _bodyMi.SetInstanceShaderParameter("pattern", (float)pattern);
        AddChild(_bodyMi);
        _head = new Node3D { Name = "Head" };
        AddChild(_head);
        _eyeMat = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color("FFE03A"), EmissionEnabled = true, Emission = new Color("FFD020"), EmissionEnergyMultiplier = 2f };
        var eyes = new MgMesh();
        foreach (float sx in new[] { -1f, 1f })
        {
            eyes.Sphere(0.085f, new Vector3(sx * 0.15f, 0.74f, -0.27f), new Color("FFE03A"), new Vector3(1f, 1.15f, 0.7f), 12);
        }
        _head.AddChild(new MeshInstance3D { Name = "Eyes", Mesh = eyes.Build(), MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, VertexColorUseAsAlbedo = true, EmissionEnabled = true, Emission = new Color("FFD020"), EmissionEnergyMultiplier = 1.5f }, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        // pupils (dark, one draw with the eyes would need a second colour: tiny separate mesh)
        var pup = new MgMesh();
        foreach (float sx in new[] { -1f, 1f }) pup.Sphere(0.035f, new Vector3(sx * 0.15f, 0.74f, -0.325f), new Color("1A1022"), null, 8);
        _head.AddChild(new MeshInstance3D { Name = "Pupils", Mesh = pup.Build(), MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, VertexColorUseAsAlbedo = true }, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        _key = new MeshInstance3D { Name = "Key", Mesh = KeyMesh(), MaterialOverride = Mg.Mat("pop_kart"), Position = new Vector3(0, 0.5f, 0.3f), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        _key.SetInstanceShaderParameter("color", slotColor);
        AddChild(_key);
        PopKartRig.SetLayers(this, layer);
    }

    private static ArrayMesh BodyMesh()
    {
        if (_body is not null) return _body;
        var m = new MgMesh();
        var slot = new Color(1, 1, 1, 1);
        Color Trim(string hex) => new(new Color(hex), 0f);
        var tin = Trim("C9CED6"); var gold = Trim("E3B03B"); var dark = Trim("2A2140"); var pink = Trim("F2A0B8"); var white = Trim("FFF6E5");
        m.Sphere(0.34f, new Vector3(0, 0.46f, 0), slot, new Vector3(1.0f, 0.95f, 0.9f), 18);              // tin body
        m.Sphere(0.29f, new Vector3(0, 0.74f, -0.02f), slot, new Vector3(1.05f, 0.9f, 0.95f), 18);         // head
        m.Sphere(0.25f, new Vector3(0, 0.44f, -0.2f), tin, new Vector3(1f, 0.95f, 0.55f), 14);              // belly plate
        for (int i = 0; i < 5; i++) m.Sphere(0.02f, new Vector3(-0.16f + i * 0.08f, 0.62f, -0.31f), gold, null, 6);   // rivets
        foreach (float sx in new[] { -1f, 1f })
        {
            m.Cyl(0.02f, 0.16f, 0.4f, new Vector3(sx * 0.42f, 0.98f, 0.0f), slot, 12, new Vector3(0, 0, -sx * 52));          // big ear
            m.Cyl(0.015f, 0.10f, 0.3f, new Vector3(sx * 0.405f, 0.97f, -0.045f), pink, 10, new Vector3(0, 0, -sx * 52));     // inner ear
            m.Box(new Vector3(0.14f, 0.07f, 0.28f), new Vector3(sx * 0.17f, 0.04f, -0.04f), dark);                              // foot
            m.Cyl(0.1f, 0.1f, 0.06f, new Vector3(sx * 0.36f, 0.14f, 0.05f), dark, 14, new Vector3(0, 0, 90));                   // wheel
            m.Cyl(0.05f, 0.05f, 0.075f, new Vector3(sx * 0.36f, 0.14f, 0.05f), gold, 10, new Vector3(0, 0, 90));                // hub
            m.Box(new Vector3(0.05f, 0.18f, 0.05f), new Vector3(sx * 0.31f, 0.5f, -0.06f), tin, new Vector3(0, 0, -sx * 40));   // arm
            m.Sphere(0.09f, new Vector3(sx * 0.4f, 0.4f, -0.1f), gold, null, 8);                                                // hand
            m.Box(new Vector3(0.14f, 0.04f, 0.04f), new Vector3(sx * 0.15f, 0.9f, -0.27f), dark, new Vector3(0, 0, sx * 22));   // angry brow
        }
        m.Box(new Vector3(0.3f, 0.06f, 0.03f), new Vector3(0, 0.62f, -0.285f), dark);                          // grin
        for (int i = 0; i < 4; i++) m.Box(new Vector3(0.04f, 0.045f, 0.03f), new Vector3(-0.105f + i * 0.07f, 0.655f, -0.29f), white);   // teeth
        m.Cyl(0.015f, 0.015f, 0.2f, new Vector3(0, 1.0f, -0.02f), dark, 8);                                      // antenna
        m.Sphere(0.045f, new Vector3(0, 1.12f, -0.02f), gold, null, 8);
        return _body = m.Build();
    }

    private static ArrayMesh KeyMesh()
    {
        if (_keyMesh is not null) return _keyMesh;
        var m = new MgMesh();
        var gold = new Color(new Color("E3B03B"), 0f);
        m.Cyl(0.03f, 0.03f, 0.22f, new Vector3(0, 0, 0.11f), gold, 10, new Vector3(90, 0, 0));
        foreach (float sx in new[] { -1f, 1f }) m.Sphere(0.12f, new Vector3(sx * 0.12f, 0, 0.24f), gold, new Vector3(1f, 1f, 0.25f), 14);
        return _keyMesh = m.Build();
    }

    /// <summary>Per frame. <paramref name="state"/> 7 running, 8 out, 9 wound down.</summary>
    public void Animate(double dt, double age, int state, float speed)
    {
        float rate = state == 7 ? 7f + speed * 0.4f : state == 9 ? 0.5f : 0f;
        _keyAngle += rate * (float)dt;
        _key.Rotation = new Vector3(0, 0, _keyAngle);
        _wobble += dt * (state == 9 ? 9 : state == 7 ? 14 : 0);
        float wob = state == 7 ? Mathf.Sin((float)_wobble) * 0.07f : state == 9 ? Mathf.Sin((float)_wobble) * 0.16f : 0f;
        _bodyMi.Rotation = new Vector3(state == 8 ? 0.35f : 0f, 0, wob);
        _head.Rotation = _bodyMi.Rotation;
        _key.Position = new Vector3(0, 0.5f, 0.3f);
        bool eyes = state != 8;
        _head.GetChild<Node3D>(0).Visible = eyes;
        float dim = state == 9 ? 0.5f + 0.5f * Mathf.Sin((float)age * 6f) * 0.5f : 1f;
        _eyeMat.EmissionEnergyMultiplier = dim * 2f;
    }

    public void SetFlash(float f) => _bodyMi.SetInstanceShaderParameter("flash", f);
    public void SetGhost(float g) => _bodyMi.SetInstanceShaderParameter("ghost", g);
}
