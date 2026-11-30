using System.Collections.Generic;
using System.Text.Json;
using Godot;
using PartyElephant.Core.Minigames;

namespace PartyElephant.Game.Debug;

/// <summary>
/// Debug renderer for Sizzle Cube, exercising <see cref="SplitScreenGrid"/>: one pan + cube per player in one shared
/// world (pans 20 m apart), one camera per cell. Each cube face is tinted by its cook level.
/// </summary>
[MinigameView("sizzle", Priority = ScreenRegistry.DebugPriority)]
public partial class DebugSizzleView : MinigameViewBase
{
    private sealed class Pan
    {
        public Node3D Root = null!, PanMesh = null!, Cube = null!;
        public StandardMaterial3D[] Faces = new StandardMaterial3D[6];
        public Label Info = null!;
    }

    private SplitScreenGrid _grid = null!;
    private readonly Dictionary<int, Pan> _pans = new();
    private const float Spacing = 20;
    // cube-local face normals: 0 +X, 1 −X, 2 +Y, 3 −Y, 4 +Z, 5 −Z
    private static readonly Vector3[] Normals = { Vector3.Right, Vector3.Left, Vector3.Up, Vector3.Down, Vector3.Back, Vector3.Forward };

    protected override void OnBegin()
    {
        _grid = new SplitScreenGrid();
        Hud.AddChild(_grid);
        _grid.Setup(Participants.Count);
        Debug3D.Lights(_grid.WorldRoot, new Color(0.2f, 0.15f, 0.12f));
        for (int i = 0; i < Participants.Count; i++)
        {
            var p = Participants[i];
            var pan = new Pan { Root = new Node3D { Position = new Vector3(i * Spacing, 0, 0) } };
            _grid.WorldRoot.AddChild(pan.Root);
            pan.PanMesh = Debug3D.Cylinder(1.4f, 0.12f, new Color(0.25f, 0.25f, 0.28f));
            pan.Root.AddChild(pan.PanMesh);
            var handle = Debug3D.Box(new Vector3(0.2f, 0.08f, 1.4f), new Color(0.35f, 0.2f, 0.1f));
            handle.Position = new Vector3(0, 0, -2f);
            pan.PanMesh.AddChild(handle);
            pan.Cube = new Node3D();
            pan.Root.AddChild(pan.Cube);
            pan.Cube.AddChild(Debug3D.Box(new Vector3(0.8f, 0.8f, 0.8f), new Color(0.95f, 0.8f, 0.75f)));
            for (int fIdx = 0; fIdx < 6; fIdx++)
            {
                var n = Normals[fIdx];
                var size = new Vector3(n.X != 0 ? 0.02f : 0.7f, n.Y != 0 ? 0.02f : 0.7f, n.Z != 0 ? 0.02f : 0.7f);
                var plate = Debug3D.Box(size, Colors.Pink);
                plate.Position = n * 0.41f;
                pan.Faces[fIdx] = (StandardMaterial3D)plate.MaterialOverride;
                pan.Cube.AddChild(plate);
            }
            var cam = new Camera3D { Fov = 45 };
            _grid.SetCamera(i, cam);
            cam.LookAtFromPosition(pan.Root.Position + new Vector3(0, 2.8f, -3.4f), pan.Root.Position + new Vector3(0, 0.4f, 0), Vector3.Up);
            pan.Info = DebugUi.Label(p.Name, 20);
            pan.Info.Position = new Vector2(8, 4);
            _grid.CellOverlay(i).AddChild(pan.Info);
            _pans[p.Id] = pan;
        }
    }

    private static Color Cook(int level)
    {
        var raw = new Color(1f, 0.62f, 0.62f);
        var done = new Color(0.78f, 0.47f, 0.16f);
        var burnt = new Color(0.12f, 0.08f, 0.06f);
        return level <= 100 ? raw.Lerp(done, level / 100f) : done.Lerp(burnt, Mathf.Clamp((level - 100) / 100f, 0, 1));
    }

    protected override void OnFrame(JsonElement frame)
    {
        var f = Frame<SizzleFrame>(frame);
        if (f is null) return;
        foreach (var p in f.Pn)
        {
            if (!_pans.TryGetValue(p.Id, out var pan)) continue;
            const float k = 0.8f / SizzlePhysics.Cube / 1000f;      // debug cube is 0.8 m; frame values are milli-units
            if (p.Pa is { Length: 5 })
            {
                var a = new Vector3(p.Pa[0], 0, p.Pa[1]) / 1000f;
                pan.PanMesh.Basis = a.Length() > 1e-6f ? new Basis(a.Normalized(), a.Length()) : Basis.Identity;
                pan.PanMesh.Position = new Vector3(p.Pa[2], p.Pa[3], p.Pa[4]) * k;
            }
            if (p.Q is { Length: 4 }) pan.Cube.Quaternion = new Quaternion(p.Q[0], p.Q[1], p.Q[2], p.Q[3]).Normalized();
            if (p.P is { Length: 3 }) pan.Cube.Position = new Vector3(p.P[0], p.P[1], p.P[2]) * k + new Vector3(0, 0.06f, 0);
            for (int i = 0; i < 6 && i < p.C.Length; i++) pan.Faces[i].AlbedoColor = Cook(p.C[i]);
            string state = p.S switch { 0 => "cooking", 1 => "FLIP!", 2 => "air", 3 => "lost", 4 => "DONE", _ => "quit" };
            pan.Info.Text = $"{NameOf(p.Id)}  {p.Nd}/6  {state}";
            pan.Info.AddThemeColorOverride("font_color", p.S == 1 ? DebugUi.Accent : p.S == 4 ? DebugUi.Good : Colors.White);
        }
        foreach (var ev in Events.Take(f.Ev))
            switch (ev.K)
            {
                case "cooked": AudioService.Sfx("cook_ding", -6); break;
                case "flip": AudioService.Sfx("flip", -6); break;
                case "land": AudioService.Sfx("cube_land", -8); break;
                case "lost": AudioService.Sfx("cube_flyoff"); break;
                case "done": AudioService.Sfx("sizzle_complete"); break;
            }
    }
}
