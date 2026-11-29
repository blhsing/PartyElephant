using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using PartyElephant.Core;

namespace PartyElephant.Game.Ui;

/// <summary>
/// Board of <see cref="RankRow"/>s in 1–3 columns (12 rows each at 36 players), filled column by column. Rows slide
/// to their new places when the order changes.
/// </summary>
public partial class RankBoard : Control
{
    private readonly Dictionary<int, RankRow> _rows = new();
    private List<int> _order = new();
    public float MaxRowHeight { get; set; } = 76;
    public float RowGap { get; set; } = 10;
    public float ColGap { get; set; } = 28;
    public int MaxColumns { get; set; } = 3;
    /// <summary>Use exactly this many columns (0 = by player count).</summary>
    public int ForceColumns { get; set; }
    public float MaxColumnWidth { get; set; } = 900;
    public IReadOnlyDictionary<int, RankRow> Rows => _rows;

    public RankBoard()
    {
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public void Build(SessionView s, IEnumerable<PlayerView> players)
    {
        foreach (var r in _rows.Values) r.QueueFree();
        _rows.Clear();
        var slots = Players.Slots(s);
        foreach (var p in players)
        {
            var row = new RankRow(p, slots.GetValueOrDefault(p.Id));
            _rows[p.Id] = row;
            AddChild(row);
        }
        if (LiveAvatars)
            foreach (var row in _rows.Values) row.UseLiveAvatar(_rows.Count <= LiveLimit);
    }

    /// <summary>Rows show avatars through the avatar component (they can react); set before <see cref="Build"/>.</summary>
    public bool LiveAvatars { get; set; }
    /// <summary>Up to this many rows the avatars animate every frame; above it they re-render only on a change.</summary>
    public int LiveLimit { get; set; } = 12;

    public Rect2 Cell(int index, int n)
    {
        int cols = ForceColumns > 0 ? ForceColumns : Math.Min(MaxColumns, n <= 12 ? 1 : n <= 24 ? 2 : 3);
        int perCol = (n + cols - 1) / cols;
        float rh = Math.Min(MaxRowHeight, (Size.Y - RowGap * (perCol - 1)) / Math.Max(1, perCol));
        float cw = Math.Min(MaxColumnWidth, (Size.X - ColGap * (cols - 1)) / cols);
        float totalW = cols * cw + (cols - 1) * ColGap;
        float totalH = perCol * rh + (perCol - 1) * RowGap;
        int col = index / perCol, row = index % perCol;
        return new Rect2((Size.X - totalW) / 2 + col * (cw + ColGap), Math.Max(0, (Size.Y - totalH) / 2) + row * (rh + RowGap), cw, rh);
    }

    /// <summary>Places the rows in this order (player ids); animated slides them and returns how many moved.</summary>
    public int Arrange(IReadOnlyList<int> order, bool animate, double stagger = 0)
    {
        _order = order.ToList();
        int moved = 0;
        for (int i = 0; i < _order.Count; i++)
        {
            if (!_rows.TryGetValue(_order[i], out var row)) continue;
            var cell = Cell(i, _order.Count);
            if (!animate)
            {
                row.Position = cell.Position;
                row.Size = cell.Size;
                continue;
            }
            row.Size = cell.Size;
            if (row.Position.DistanceTo(cell.Position) < 1) continue;
            moved++;
            row.ZIndex = 1;
            var tw = row.CreateTween();
            tw.TweenProperty(row, "position", cell.Position, 0.55).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.InOut).SetDelay(i * stagger);
            tw.TweenCallback(Callable.From(() => row.ZIndex = 0));
        }
        return moved;
    }

    public override void _Notification(int what)
    {
        if (what == NotificationResized && _order.Count > 0) Arrange(_order, false);
    }
}
