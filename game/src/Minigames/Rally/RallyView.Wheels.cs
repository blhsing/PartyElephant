using System;
using Godot;

namespace PartyElephant.Game.Minigames;

public partial class RallyView
{
    /// <summary>The visible parts of one kart (live or replay copy): the near body without wheels, the four wheels, and the far body with the wheels baked in.</summary>
    private sealed class KartRig
    {
        public MeshInstance3D Body = null!;
        public float Heave;          // the body's bounce (BodyBounce): the wheels, children of the body, are moved back down by it
        public MeshInstance3D? Far;
        public MeshInstance3D[] Wheels = [];
        public MeshInstance3D?[] FarWheels = [];   // flat wheels drawn with the far body (beyond the near range), posed like the near ones
        public float[] Roll = new float[4];
        public float Steer, YawPrev, SpeedPrev, Bob;
        public bool Init;
        public RallyKartModel Model = null!;
        public MeshInstance3D[] FlashParts = [];
    }

    private static void SetSlotParams(GeometryInstance3D m, int paint)
    {
        m.SetInstanceShaderParameter("color", Mg.SlotColor(paint));
        m.SetInstanceShaderParameter("color2", Mg.SlotColor2(paint));
        m.SetInstanceShaderParameter("pattern", (float)Mg.SlotTone(paint));
    }

    /// <summary>Builds the body (near, wheel-less), the wheels and the far body of a kart under <paramref name="root"/> on the given render layers.</summary>
    private static KartRig BuildKartRig(Node3D root, RallyKartModel model, int paint, uint layers, Material kartMat, Material slotMat, Material hullMat)
    {
        var rig = new KartRig { Model = model };
        bool split = model.BodyNear is not null;
        Material? over = model.Textured || split ? null : model.FromGlb ? kartMat : slotMat;
        var body = new MeshInstance3D { Name = "Body", Mesh = split ? model.BodyNear : model.Body, MaterialOverride = over, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Layers = layers };
        SetSlotParams(body, paint);
        root.AddChild(body);
        rig.Body = body;
        var flash = new System.Collections.Generic.List<MeshInstance3D> { body };
        if (model.Outline is not null)
            body.AddChild(new MeshInstance3D { Name = "Hull", Mesh = model.Outline, MaterialOverride = hullMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Layers = layers, VisibilityRangeEnd = split ? RallyKartModel.NearRange + 6 : 0 });
        if (split)
        {
            body.VisibilityRangeEnd = RallyKartModel.NearRange; body.VisibilityRangeEndMargin = 3f;
            var far = new MeshInstance3D { Name = "BodyFar", Mesh = model.Body, MaterialOverride = model.Textured ? null : kartMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Layers = layers, VisibilityRangeBegin = RallyKartModel.NearRange, VisibilityRangeBeginMargin = 3f };
            SetSlotParams(far, paint);
            body.AddChild(far);
            rig.Far = far; flash.Add(far);
            rig.Wheels = new MeshInstance3D[model.Wheels.Length];
            for (int i = 0; i < model.Wheels.Length; i++)
            {
                var w = model.Wheels[i];
                var wi = new MeshInstance3D { Name = "Wheel" + i, Mesh = w.Mesh, Position = w.Hub, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Layers = layers, VisibilityRangeEnd = RallyKartModel.NearRange, VisibilityRangeEndMargin = 3f };
                body.AddChild(wi);
                rig.Wheels[i] = wi; flash.Add(wi);
            }
            rig.Roll = new float[model.Wheels.Length];
            rig.FarWheels = new MeshInstance3D?[model.Wheels.Length];
            if (model.FarWheels.Length == model.Wheels.Length)
                for (int i = 0; i < model.FarWheels.Length; i++)
                {
                    var w = model.FarWheels[i];
                    var fw = new MeshInstance3D { Name = "WheelFar" + i, Mesh = w.Mesh, MaterialOverride = model.Textured ? null : kartMat, Position = w.Hub, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Layers = layers, VisibilityRangeBegin = RallyKartModel.NearRange, VisibilityRangeBeginMargin = 3f, VisibilityRangeEnd = FarWheelRange };
                    SetSlotParams(fw, paint);
                    body.AddChild(fw);
                    rig.FarWheels[i] = fw; flash.Add(fw);
                }
        }
        rig.FlashParts = flash.ToArray();
        return rig;
    }

    /// <summary>Wheels turn with the ground speed (an angular speed cap keeps a 40 m/s tyre from strobing), the front pair steers with the yaw rate, a hard brake locks them, a little suspension movement.</summary>
    /// <summary>Beyond this the far wheels are not drawn or posed (a tyre is a few pixels).</summary>
    private const float FarWheelRange = 160f;

    /// <summary>The most a wheel turns in one frame: under a quarter of the spoke spacing of a five-spoke rim, so at any frame rate it reads as turning
    /// forward, never frozen or backwards (26 rad/s at 20 fps is a whole spoke a frame: the wagon-wheel effect made fast karts look parked).</summary>
    public const float MaxWheelStep = 0.3f;

    /// <param name="rollDt">Time the wheels roll through this frame (the clip time in a slow-motion replay); negative: <paramref name="dt"/>.</param>
    private static void UpdateWheels(KartRig rig, float speed, float yaw, float dist, double dt, double age, int phase, bool moving, double rollDt = -1)
    {
        var ws = rig.Wheels;
        if (ws.Length == 0 || dt < 1e-5) return;
        float fdt = (float)dt;
        if (!rig.Init) { rig.Init = true; rig.YawPrev = yaw; rig.SpeedPrev = speed; }
        float dyaw = Mathf.Wrap(yaw - rig.YawPrev, -Mathf.Pi, Mathf.Pi); rig.YawPrev = yaw;
        float rate = Math.Abs(dyaw) > 1.2f ? 0 : dyaw / fdt;
        float steerTarget = moving ? Mathf.Clamp(-Mathf.Atan(1.4f * rate / Math.Max(speed, 3f)), -0.5f, 0.5f) : 0;
        rig.Steer = Mathf.Lerp(rig.Steer, steerTarget, 1f - Mathf.Exp(-14f * fdt));
        float decel = (rig.SpeedPrev - speed) / fdt; rig.SpeedPrev = speed;
        bool locked = decel > 24f && speed > 1.5f;                       // a hard brake: the tyres stop turning while the kart still slides
        var model = rig.Model;
        bool near = dist < RallyKartModel.NearRange + 8f, far = dist > RallyKartModel.NearRange - 8f && dist < FarWheelRange + 4f;
        float amp = Mathf.Clamp(speed / 20f, 0, 1) * 0.014f;
        for (int i = 0; i < ws.Length; i++)
        {
            float w = Math.Min(speed / model.Wheels[i].Radius, 26f);     // rad/s, capped: 26 rad/s is 0.43 rad per frame at 60 fps
            if (!locked && moving) rig.Roll[i] -= Math.Min(w * (rollDt >= 0 ? (float)rollDt : fdt), MaxWheelStep);
            if (rig.Roll[i] < -60f) rig.Roll[i] += 62.831853f;           // keep the float precise
            if (!near && !far) continue;
            var basis = new Basis(Vector3.Up, model.Wheels[i].Front ? rig.Steer : 0f) * new Basis(Vector3.Right, rig.Roll[i]);
            float bob = amp * Mathf.Sin((float)age * 15f + (i + phase) * 1.9f);
            var lift = new Vector3(0, bob - rig.Heave, 0);
            if (near) ws[i].Transform = new Transform3D(basis, model.Wheels[i].Hub + lift);
            if (far && i < rig.FarWheels.Length && rig.FarWheels[i] is { } fw) fw.Transform = new Transform3D(basis, model.FarWheels[i].Hub + lift);
        }
    }

    private static void SetFlash(KartRig rig, float blink)
    {
        foreach (var p in rig.FlashParts) p.SetInstanceShaderParameter("flash", blink);
    }
}
