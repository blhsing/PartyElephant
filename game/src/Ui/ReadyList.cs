using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using PartyElephant.Core;

namespace PartyElephant.Game.Ui;

/// <summary>
/// Compact live checklist of players (practice ready list, pause list): one pill per player with slot marker,
/// name and a state bauble, drawn in code so 36 rows stay cheap. One column up to 12 players, two up to 36.
/// </summary>
public partial class ReadyList : Control
{
    private sealed class Row
    {
        public PlayerView P = null!;
        public int Slot;
        public bool Ready;
        public double Punch = -1;
        public bool Emote;
    }

    private readonly List<Row> _rows = new();
    private double _t;
    private bool _animating;
    public Func<PlayerView, bool> IsReady { get; set; } = p => p.Ready;
    public string? ReadySfx { get; set; } = "ui_ready";

    public ReadyList()
    {
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public void Sync(SessionView s, IEnumerable<PlayerView> players)
    {
        var slots = Players.Slots(s);
        var old = _rows.ToDictionary(r => r.P.Id);
        _rows.Clear();
        foreach (var p in players)
        {
            bool ready = IsReady(p);
            var row = new Row { P = p, Slot = slots.GetValueOrDefault(p.Id), Ready = ready };
            if (old.TryGetValue(p.Id, out var o))
            {
                row.Punch = o.Punch;
                if (ready && !o.Ready) { row.Punch = _t; row.Emote = true; _animating = true; if (ReadySfx is not null) AudioService.Sfx(ReadySfx); }
            }
            _rows.Add(row);
        }
        QueueRedraw();
    }

    public override void _Process(double delta)
    {
        _t += delta;
        if (!_animating) return;
        _animating = _rows.Any(r => r.Punch >= 0 && _t - r.Punch < 0.5);
        QueueRedraw();
    }

    public override void _Draw()
    {
        int n = _rows.Count;
        if (n == 0) return;
        int cols = n > 12 ? 2 : 1;
        int perCol = (n + cols - 1) / cols;
        float gap = n > 24 ? 4 : 6;
        float rh = Mathf.Clamp((Size.Y - gap * (perCol - 1)) / perCol, 32, 64);
        float cw = (Size.X - (cols - 1) * 10) / cols;
        int fs = (int)Mathf.Clamp(rh * 0.56f, 24, 32);
        var font = Fonts.Bold;
        for (int i = 0; i < n; i++)
        {
            var r = _rows[i];
            int col = i / perCol, rowI = i % perCol;
            var rect = new Rect2(col * (cw + 10), rowI * (rh + gap), cw, rh);
            if (r.Emote)
            {
                // "ready" reaction of the avatar: a small live head pumps its fist next to the name
                r.Emote = false;
                var at = rect.Position + new Vector2(rect.Size.X * 0.62f, rect.Size.Y * 0.5f);
                string avatar = r.P.AvatarId;
                Callable.From(() => AvatarAdapter.PopFace(this, at, avatar, Situation.Ready, Mathf.Clamp(rh * 1.5f, 56, 88))).CallDeferred();
            }
            float k = 1;
            if (r.Punch >= 0)
            {
                float u = (float)(_t - r.Punch) / 0.4f;
                if (u < 1) k = 1 + 0.12f * Mathf.Sin(u * Mathf.Pi);
            }
            DrawSetTransform(rect.GetCenter(), 0, new Vector2(k, k));
            var local = new Rect2(-rect.Size / 2, rect.Size);
            bool off = !r.P.Connected && !r.P.IsBot;
            var pill = new StyleBoxFlat
            {
                BgColor = r.Ready ? new Color("DDF6E6") : off ? new Color("FFE3C2") : Pal.Cream, BorderColor = r.Ready ? Pal.DeepPine : Pal.Ink, AntiAliasing = true,
                ShadowColor = new Color(Pal.Ink, 0.3f), ShadowSize = 4, ShadowOffset = new Vector2(0, 3),
            };
            pill.SetBorderWidthAll(3);
            pill.SetCornerRadiusAll((int)(rh / 2));
            DrawStyleBox(pill, local);
            float ms = rh - 10;
            SlotMarker.Draw(this, new Rect2(local.Position.X + 6, -ms / 2, ms, ms), r.Slot);
            float bs = rh - 8;
            string glyph = off ? "wifiOff" : r.P.Hidden ? "eye" : r.Ready ? "check" : "hourglass";
            Color bc = off ? Pal.Tangerine : r.P.Hidden ? Pal.Gold : r.Ready ? Pal.Pine : new Color("C9BEDD");
            Bubble.Draw(this, new Rect2(local.End.X - bs - 4, -bs / 2, bs, bs), glyph, bc);
            float tx = local.Position.X + 6 + ms + 8;
            float tw = local.End.X - bs - 10 - tx;
            int f = fs;
            while (f > 22 && font.GetStringSize(r.P.Name, HorizontalAlignment.Left, -1, f).X > tw) f -= 2;
            float by = (font.GetAscent(f) - font.GetDescent(f)) / 2;
            DrawString(font, new Vector2(tx, by), r.P.Name, HorizontalAlignment.Left, tw, f, Pal.Ink, TextServer.JustificationFlag.None,
                TextServer.Direction.Auto, TextServer.Orientation.Horizontal);
        }
        DrawSetTransform(Vector2.Zero, 0, Vector2.One);
    }
}
