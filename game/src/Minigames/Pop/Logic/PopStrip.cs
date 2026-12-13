using System;
using System.Collections.Generic;

namespace PartyElephant.Game.Pop;

public enum PopGroup { Alive, Gremlin, Out }

/// <summary>What the HUD knows about one kart for the balloon strip. <paramref name="OutOrder"/>: 0 = still in, else 1 for the first kart knocked out, 2 for the next ...</summary>
public readonly record struct PopStripIn(int Id, int Seat, string Name, int Balloons, int Pops, int State, int OutOrder);

public sealed record PopStripRow(int Id, int Seat, string Name, int Balloons, int Pops, int State, int OutOrder, PopGroup Group, int Rank);

/// <summary>Layout numbers of the strip: full rows up to 12 players, compact chips in columns above.</summary>
public readonly record struct PopStripLayout(bool Compact, int Columns, int RowsPerColumn, float RowHeight, float ChipWidth, int FontSize, float PanelWidth);

/// <summary>Ordering and layout of the balloon strip (everyone's balloons, gremlins and knocked-out karts included).</summary>
public static class PopStrip
{
    public static PopGroup GroupOf(int balloons, int state) =>
        balloons > 0 && state is not (5 or 6 or 7 or 8 or 9) ? PopGroup.Alive : state is 7 or 8 or 9 ? PopGroup.Gremlin : PopGroup.Out;

    /// <summary>Alive karts by balloons then pops then name; then the gremlins by pops then name; then the knocked-out by the order they went out (later is better).</summary>
    public static List<PopStripRow> Order(IEnumerable<PopStripIn> input)
    {
        var list = new List<PopStripIn>(input);
        list.Sort((a, b) =>
        {
            var ga = GroupOf(a.Balloons, a.State); var gb = GroupOf(b.Balloons, b.State);
            if (ga != gb) return ga.CompareTo(gb);
            int c;
            if (ga == PopGroup.Out)
            {
                c = b.OutOrder.CompareTo(a.OutOrder);
                if (c != 0) return c;
            }
            else if (ga == PopGroup.Alive)
            {
                c = b.Balloons.CompareTo(a.Balloons);
                if (c != 0) return c;
            }
            c = b.Pops.CompareTo(a.Pops);
            if (c != 0) return c;
            c = string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
            return c != 0 ? c : a.Id.CompareTo(b.Id);
        });
        var rows = new List<PopStripRow>(list.Count);
        for (int i = 0; i < list.Count; i++)
        {
            var k = list[i];
            rows.Add(new PopStripRow(k.Id, k.Seat, k.Name, k.Balloons, k.Pops, k.State, k.OutOrder, GroupOf(k.Balloons, k.State), i + 1));
        }
        return rows;
    }

    public static PopStripLayout Layout(int players)
    {
        if (players <= 12) return new(false, 1, Math.Max(1, players), 40f, 0f, 27, 372f);
        int cols = 2;
        int rows = (players + cols - 1) / cols;
        return new(true, cols, rows, 34f, 186f, 21, cols * 190f + 12);
    }

    /// <summary>Row index to column and row for the compact grid (column-major so the best sit in the first column).</summary>
    public static (int Col, int Row) Cell(int index, in PopStripLayout l) => (index / l.RowsPerColumn, index % l.RowsPerColumn);
}
