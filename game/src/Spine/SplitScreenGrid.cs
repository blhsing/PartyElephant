using System;
using System.Collections.Generic;
using Godot;

namespace PartyElephant.Game;

/// <summary>
/// Split-screen helper (docs/ARCHITECTURE.md §4): n cells in a ceil(√n) × ceil(n / cols) grid (1×1 … 6×6), each a
/// <see cref="SubViewport"/> rendering ONE shared <see cref="World3D"/> through its own <see cref="Camera3D"/>.
/// Put the 3D content under <see cref="WorldRoot"/>, give each cell a camera with <see cref="SetCamera"/>, and draw
/// per-cell 2D (names, progress) into <see cref="CellOverlay"/>. A partly filled last row is centred.
/// <code>
/// var grid = new SplitScreenGrid();
/// Hud.AddChild(grid);                 // full-rect Control; MinigameViewBase.Hud is a good parent
/// grid.Setup(Participants.Count);
/// grid.WorldRoot.AddChild(myPans);    // shared 3D scene
/// grid.SetCamera(i, new Camera3D { Position = …, Fov = 40 });
/// grid.CellOverlay(i).AddChild(new Label { Text = name });
/// </code>
/// </summary>
public partial class SplitScreenGrid : Control
{
    public const int MaxSide = 6;

    /// <summary>The shared world every cell renders.</summary>
    public World3D World { get; } = new();
    /// <summary>Parent for the shared 3D content (lives in a hidden holder viewport using <see cref="World"/>).</summary>
    public Node3D WorldRoot { get; private set; } = null!;
    public int Count { get; private set; }
    public int Columns { get; private set; }
    public int Rows { get; private set; }
    /// <summary>Gap between cells in design pixels.</summary>
    public float Gap { get; set; } = 6;
    /// <summary>Colour behind the cells (visible in the gaps and empty cells).</summary>
    public Color Background { get; set; } = new(0.05f, 0.04f, 0.08f);

    private readonly List<SubViewportContainer> _containers = new();
    private readonly List<SubViewport> _viewports = new();
    private readonly List<Control> _overlays = new();
    private SubViewport _holder = null!;
    private ColorRect _bg = null!;

    public SplitScreenGrid()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _bg = new ColorRect { Color = Background, MouseFilter = MouseFilterEnum.Ignore };
        _bg.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(_bg);
        _holder = new SubViewport
        {
            Name = "WorldHolder",
            Size = new Vector2I(2, 2),
            World3D = World,
            OwnWorld3D = false,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled,
        };
        AddChild(_holder);
        WorldRoot = new Node3D { Name = "WorldRoot" };
        _holder.AddChild(WorldRoot);
    }

    /// <summary>Creates <paramref name="n"/> cells (1..36). Can be called again to re-layout (cameras are kept by index).</summary>
    public void Setup(int n)
    {
        n = Math.Clamp(n, 1, MaxSide * MaxSide);
        Count = n;
        Columns = Math.Min(MaxSide, (int)Math.Ceiling(Math.Sqrt(n)));
        Rows = (int)Math.Ceiling(n / (double)Columns);
        _bg.Color = Background;
        while (_containers.Count < n)
        {
            var vp = new SubViewport
            {
                World3D = World,
                OwnWorld3D = false,
                HandleInputLocally = false,
                RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
                Msaa3D = Viewport.Msaa.Disabled,
                ScreenSpaceAA = Viewport.ScreenSpaceAAEnum.Fxaa,
            };
            // not stretched: the viewport renders at the screen's real pixel size and the container is scaled down to the
            // cell (with a 1920×1080 canvas on a bigger screen a stretched cell was rendered small and blown up: blurry)
            var c = new SubViewportContainer { Stretch = false, MouseFilter = MouseFilterEnum.Ignore };
            c.AddChild(vp);
            var overlay = new Control { MouseFilter = MouseFilterEnum.Ignore, ClipContents = true };   // clip: a name tag near the edge must not spill into the next cell or the empty space
            AddChild(c);
            AddChild(overlay);
            _containers.Add(c);
            _viewports.Add(vp);
            _overlays.Add(overlay);
        }
        for (int i = 0; i < _containers.Count; i++)
        {
            bool on = i < n;
            _containers[i].Visible = on;
            _overlays[i].Visible = on;
            _viewports[i].RenderTargetUpdateMode = on ? SubViewport.UpdateMode.Always : SubViewport.UpdateMode.Disabled;
            _viewports[i].Msaa3D = n <= 9 ? Viewport.Msaa.Msaa2X : Viewport.Msaa.Disabled;   // few, big cells: smooth edges
        }
        Layout();
    }

    public SubViewport CellViewport(int cell) => _viewports[cell];
    /// <summary>A Control exactly over the cell, for names and per-player HUD.</summary>
    public Control CellOverlay(int cell) => _overlays[cell];

    /// <summary>Makes <paramref name="camera"/> the camera of a cell (reparents it into the cell's viewport).</summary>
    public void SetCamera(int cell, Camera3D camera)
    {
        var vp = _viewports[cell];
        foreach (var child in vp.GetChildren()) if (child is Camera3D old && old != camera) old.QueueFree();
        if (camera.GetParent() is { } p) p.RemoveChild(camera);
        vp.AddChild(camera);
        camera.Current = true;
    }

    public Camera3D? CameraOf(int cell) => _viewports[cell].GetCamera3D();

    /// <summary>Cell rectangle in this control's local coordinates.</summary>
    public Rect2 CellRect(int cell)
    {
        var size = Size;
        float w = (size.X - Gap * (Columns + 1)) / Columns;
        float h = (size.Y - Gap * (Rows + 1)) / Rows;
        int row = cell / Columns, col = cell % Columns;
        int inRow = row == Rows - 1 ? Count - row * Columns : Columns;
        float offset = (Columns - inRow) * (w + Gap) / 2f;
        return new Rect2(Gap + offset + col * (w + Gap), Gap + row * (h + Gap), w, h);
    }

    public override void _Notification(int what)
    {
        if (what == NotificationResized) Layout();
    }

    /// <summary>Screen pixels per canvas unit (the window may be bigger than the 1920×1080 design canvas).</summary>
    private float PixelScale()
    {
        var vis = GetViewportRect().Size;
        return vis.X > 1 ? Mathf.Clamp(GetWindow().Size.X / vis.X, 1f, 2f) : 1f;
    }

    private float _pixelScale = 1;

    public override void _Process(double delta)
    {
        if (Count > 0 && !Mathf.IsEqualApprox(PixelScale(), _pixelScale)) Layout();
    }

    private void Layout()
    {
        if (Count == 0) return;
        _pixelScale = PixelScale();
        for (int i = 0; i < Count; i++)
        {
            var r = CellRect(i);
            var px = new Vector2I(Mathf.Max(2, Mathf.RoundToInt(r.Size.X * _pixelScale)), Mathf.Max(2, Mathf.RoundToInt(r.Size.Y * _pixelScale)));
            _viewports[i].Size = px;
            _containers[i].Position = r.Position;
            _containers[i].Size = px;
            _containers[i].Scale = Vector2.One / _pixelScale;
            _overlays[i].Position = r.Position;
            _overlays[i].Size = r.Size;
        }
    }
}
