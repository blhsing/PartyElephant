using System;
using Godot;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Kart headlights for the dark (the night variant and a sunset run's final lap), with no real lights: two warm flares on each kart's nose
/// (camera-facing sprites, bright enough to bloom) and the beams on the road ahead: a V of light that widens forward from each lamp and fades
/// out before every edge, so it never shows a square. The beams are projected decals (one per kart, emission only, on the world layer), so
/// they lie on whatever surface is ahead (a crest, a dip, banking, the snow beside a bend) instead of a flat quad that sank under the road or
/// hung over it; the flares are one multimesh. <see cref="Level"/> 0 hides everything.
/// </summary>
public sealed class RallyHeadlights
{
    private readonly MultiMeshInstance3D _flares;
    private readonly StandardMaterial3D _flareMat;
    private readonly Decal[] _pools;
    /// <summary>Height of the decal's projection box (m): the surface may be this far above or below the kart's floor plane at the far end.</summary>
    private const float PoolH = 5f;
    private static readonly Color PoolTint = new(1f, 0.86f, 0.62f);
    private readonly int _n;
    /// <summary>Size of the beam quad on the road (width across the kart, length ahead of the nose), metres.</summary>
    private const float PoolW = 8f, PoolL = 13f;
    /// <summary>Flare colour (HDR: a little bloom, not a blinding one) and size, metres.</summary>
    private static readonly Color FlareHdr = new(1.35f, 1.2f, 0.95f);
    private const float FlareSize = 0.42f;
    public float Level { get; private set; } = -1f;

    public RallyHeadlights(Node3D world, int karts, uint surfaceLayers = 1)
    {
        _n = karts;
        _flareMat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, BlendMode = BaseMaterial3D.BlendModeEnum.Add,
            AlbedoTexture = RallyAtmosphere.Flake, BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled, BillboardKeepScale = true,
            NoDepthTest = false, DisableReceiveShadows = true, CullMode = BaseMaterial3D.CullModeEnum.Disabled, DisableFog = false,
            AlbedoColor = new Color(FlareHdr.R, FlareHdr.G, FlareHdr.B, 0f),
            // a close camera (winner, impact and chase shots in front of the kart) would look straight into two screen-filling glows:
            // they fade out inside a few metres of the camera
            DistanceFadeMode = BaseMaterial3D.DistanceFadeModeEnum.PixelAlpha, DistanceFadeMinDistance = 1.5f, DistanceFadeMaxDistance = 7f,
        };
        _flares = Mg.Multi(new QuadMesh { Size = new Vector2(FlareSize, FlareSize) }, karts * 2, _flareMat, "HeadlightFlares");
        _flares.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off; _flares.Visible = false; world.AddChild(_flares);
        var tex = PoolTexture();
        _pools = new Decal[karts];
        for (int i = 0; i < karts; i++)
        {
            // emission only: the beam adds light to the road, it does not paint it; only the world (road, terrain, props) takes it, never a kart
            _pools[i] = new Decal
            {
                Name = "HeadlightPool" + i, Size = new Vector3(PoolW, PoolH, PoolL), TextureEmission = tex, EmissionEnergy = 0f, Modulate = PoolTint,
                CullMask = surfaceLayers, NormalFade = 0.35f, UpperFade = 0.15f, LowerFade = 0.4f,
                DistanceFadeEnabled = true, DistanceFadeBegin = 90f, DistanceFadeLength = 30f, Visible = false,
            };
            world.AddChild(_pools[i]);
        }
    }

    private static Texture2D PoolTexture()
    {
        // Two beams, one per lamp (0.55 of the half width either side of the centre, as the flares), each a cone of about 16 degrees either
        // side of straight ahead with soft edges: together a V that starts narrow at the nose and widens down the road. Brightness rises over
        // the first metre (no hard line at the bumper) and fades out well before the far end, and a margin keeps every edge of the quad dark.
        const int w = 128, h = 208;
        var img = Image.CreateEmpty(w, h, false, Image.Format.Rgba8);
        float lamp = 0.55f;                                        // x of each lamp, metres, for a ~1 m wide kart; the Place call sets nothing else
        float tanCore = MathF.Tan(4f * MathF.PI / 180f), tanSoft = MathF.Tan(22f * MathF.PI / 180f);
        for (int py = 0; py < h; py++)
        {
            float d = (h - 1 - py + 0.5f) / h * PoolL;                  // metres ahead of the nose (UV y = 1 at the kart)
            for (int px = 0; px < w; px++)
            {
                float x = ((px + 0.5f) / w - 0.5f) * PoolW;
                float a = 0f;
                foreach (float lx in stackalloc float[] { -lamp, lamp })
                {
                    float t = MathF.Abs(x - lx) / (d + 0.35f);              // tan of the angle off the beam's axis (apex just behind the lamp)
                    float cone = 1f - Smooth(tanCore, tanSoft, t);             // brightest along the axis, fading smoothly to the sides
                    a = a + cone - a * cone;                                      // the two beams add where they overlap, never past 1
                }
                float near = Smooth(0f, 1.0f, d), far = 1f - Smooth(PoolL * 0.35f, PoolL * 0.92f, d);
                float edge = Smooth(0f, 0.08f, MathF.Min((px + 0.5f) / w, 1f - (px + 0.5f) / w));
                a *= near * far * edge * 0.6f;
                img.SetPixel(px, py, new Color(a, a, a, a));       // a decal's emission ignores alpha: the shape is in the colour
            }
        }
        return ImageTexture.CreateFromImage(img);
    }

    private static float Smooth(float e0, float e1, float x) { float t = Math.Clamp((x - e0) / (e1 - e0), 0f, 1f); return t * t * (3f - 2f * t); }

    /// <summary>Sets the brightness 0..1 (0 hides both multimeshes: no cost in daylight).</summary>
    public void SetLevel(float level)
    {
        level = Mathf.Clamp(level, 0f, 1f);
        if (Math.Abs(level - Level) < 0.004f) return;
        Level = level;
        bool on = level > 0.005f;
        _flares.Visible = on;
        foreach (var d in _pools) { d.EmissionEnergy = 1.1f * level; if (!on) d.Visible = false; }
        _flareMat.AlbedoColor = new Color(FlareHdr.R, FlareHdr.G, FlareHdr.B, 0.85f * level);
    }

    /// <summary>Per frame: kart <paramref name="i"/>'s pose (its root: floor centre, forward -Z), its half width and length; <paramref name="show"/> false hides it.</summary>
    public void Place(int i, in Transform3D pose, float halfWidth, float halfLength, bool show)
    {
        if (i < 0 || i >= _n || Level <= 0.005f) return;
        var fm = _flares.Multimesh; var pool = _pools[i];
        if (!show)
        {
            fm.SetInstanceTransform(i * 2, Mg.Hidden); fm.SetInstanceTransform(i * 2 + 1, Mg.Hidden); pool.Visible = false;
            return;
        }
        float x = halfWidth * 0.55f, z = -halfLength * 0.98f;
        fm.SetInstanceTransform(i * 2, new Transform3D(Basis.Identity, pose * new Vector3(-x, 0.55f, z)));
        fm.SetInstanceTransform(i * 2 + 1, new Transform3D(Basis.Identity, pose * new Vector3(x, 0.55f, z)));
        // the beam's box starts at the nose, centred a little over the kart's floor plane; it projects straight down the kart's up axis onto
        // whatever lies under it within PoolH / 2 either way
        pool.GlobalTransform = new Transform3D(pose.Basis.Orthonormalized(), pose * new Vector3(0, 0.4f, -halfLength * 0.98f - PoolL * 0.5f));
        pool.Visible = true;
    }
}
