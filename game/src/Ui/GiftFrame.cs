using System;
using Godot;
using PartyElephant.Core;

namespace PartyElephant.Game.Ui;

/// <summary>
/// One gift in a polaroid frame: the photo thumbnail (from the server, cover-fit, rounded), the gift number, steal
/// pips and the locked padlock, and below it the owner (slot marker, portrait, name). Other states: still wrapped
/// (a gift-box sprite), waiting for the photo (camera), empty hands. Raises <see cref="Hovered"/> for the preview.
/// </summary>
public partial class GiftFrame : Control
{
    public enum Mode { Photo, Wrapped, Awaiting, Empty }

    private readonly PanelBox _bg = new();
    private readonly TextureRect _photo = new(), _prop = new(), _owner = new();
    private readonly ShaderMaterial _photoMat = new(), _ownerMat = new();
    private readonly Label _note;
    private readonly FitLabel _name;
    private readonly Bubble _number = new("gift", Pal.Gold);
    private readonly Bubble _lock = new("lock", Pal.Grape);
    private readonly Bubble _crop = new("crop", Pal.Ice) { Visible = false };
    private readonly Bubble _bonus = new("star", Pal.Gold) { Visible = false };
    private readonly Icon _camera = new("camera", 64, Pal.InkSoft);
    private readonly Control _pips = new();
    private readonly SlotMarker _marker = new(0);
    private readonly PriceTag _price = new();
    private PriceStatus _priceStatus;
    private GiftPrice? _priceValue;
    private string? _giftId;
    private int _version = -1, _slot = -1, _steals, _limit;
    private Mode _mode = Mode.Empty;
    private Color _glow = new(0, 0, 0, 0);
    private double _t;
    private float _tilt;

    public string? GiftId => _giftId;
    public int PhotoVersion => _version;
    public Mode State => _mode;
    public bool HasPhoto => _mode == Mode.Photo && _photo.Texture is not null;
    public Texture2D? Thumb => _photo.Texture;
    /// <summary>Small "auto-cropped" badge on the photo corner (PLAN §5 Auto-crop).</summary>
    public bool Cropped { get => _crop.Visible; set => _crop.Visible = value && _mode == Mode.Photo; }
    /// <summary>This player also won a Santa's Bonus Sack gift (gold star badge, any frame state).</summary>
    public bool Bonus { get => _bonus.Visible; set { _bonus.Visible = value; Layout(); } }
    /// <summary>Custom photo source (gift id, full size) instead of the game photo cache, e.g. history in a fixed variant.</summary>
    public System.Func<string, bool, System.Threading.Tasks.Task<Texture2D?>>? Loader { get; set; }
    public event Action<GiftFrame, bool>? Hovered;
    /// <summary>Rectangle of the photo in global (canvas) coordinates.</summary>
    public Rect2 PhotoRect => new(_photo.GlobalPosition, _photo.Size * _photo.GetGlobalTransform().Scale);

    public GiftFrame()
    {
        MouseFilter = MouseFilterEnum.Pass;
        _bg.Fill(Pal.Snow, new Color("FBF3E4")).Radius(16).Border(4).Ring(0).Shadow(10, 6, 0.32f);
        AddChild(_bg);
        foreach (var (t, m) in new[] { (_photo, _photoMat), (_owner, _ownerMat) })
        {
            t.ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize;
            t.StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered;
            t.MouseFilter = MouseFilterEnum.Ignore;
            m.Shader = Kit.Shader("round");
            t.Material = m;
            AddChild(t);
        }
        _photo.MouseFilter = MouseFilterEnum.Pass;
        _photo.MouseEntered += () => Hovered?.Invoke(this, true);
        _photo.MouseExited += () => Hovered?.Invoke(this, false);
        _prop.ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize;
        _prop.StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered;
        _prop.MouseFilter = MouseFilterEnum.Ignore;
        AddChild(_prop);
        AddChild(_camera);
        _name = Kit.Name("", 26, Pal.Ink);
        _name.ClipText = true;
        _name.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        AddChild(_name);
        _note = Kit.Text("", 24, Pal.InkSoft, true, 0, null, HorizontalAlignment.Center);
        _note.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        AddChild(_note);
        _pips.MouseFilter = MouseFilterEnum.Ignore;
        _pips.Draw += DrawPips;
        AddChild(_pips);
        AddChild(_marker);
        _marker.Visible = false;
        _marker.CustomMinimumSize = Vector2.Zero;
        _number.CustomMinimumSize = Vector2.Zero;
        _lock.CustomMinimumSize = Vector2.Zero;
        AddChild(_number);
        AddChild(_lock);
        _crop.CustomMinimumSize = Vector2.Zero;
        _crop.MouseFilter = MouseFilterEnum.Ignore;
        AddChild(_crop);
        _bonus.CustomMinimumSize = Vector2.Zero;
        _bonus.MouseFilter = MouseFilterEnum.Ignore;
        AddChild(_bonus);
        AddChild(_price);
        _lock.Visible = false;
        _camera.Visible = false;
    }

    /// <summary>Gold / grape halo around the frame (current player, stealable gift); transparent = none.</summary>
    public Color Glow
    {
        get => _glow;
        set
        {
            if (_glow == value) return;
            _glow = value;
            _bg.Set("border_color", value.A > 0 ? value.Darker(0.25f) : Pal.Ink);
            _bg.Set("sticker", value.A > 0 ? 5f : 0f);
            _bg.Set("shadow_color", value.A > 0 ? new Color(value, 0.75f) : new Color(Pal.Ink, 0.32f));
            _bg.Set("shadow_blur", value.A > 0 ? 22f : 10f);
        }
    }

    /// <summary>The AI price estimate (docs/GIFT_PRICE_PLAN.md): the ticket, the shimmer while pending, nothing when
    /// none, hidden or off. Pops in whenever it arrives.</summary>
    public void SetPrice(PriceStatus status, GiftPrice? price)
    {
        _priceStatus = _mode == Mode.Photo ? status : PriceStatus.None;
        _priceValue = _mode == Mode.Photo ? price : null;
        PlacePrice();
    }

    /// <summary>The ticket (tests and screenshots).</summary>
    public PriceTag PriceTicket => _price;

    private void PlacePrice()
    {
        float w = Size.X;
        if (w < 8) return;
        var pr = new Rect2(_photo.Position, _photo.Size);
        bool small = w < 170;
        // clear of the steal pips (bottom-right row) and the crop badge above them
        int pips = Math.Min(Math.Max(_steals, Math.Min(_limit, 6)), 8);
        float pipsW = pips > 0 ? 8 + pips * 22 : 0;
        float cropW = _crop.Visible ? _crop.Size.X + 8 : 0;
        // as wide as the text needs (exact figures are never cut), up to the photo width minus the pips / crop badge
        float max = small ? pr.Size.X - 18 : Math.Min(300, Math.Max(pr.Size.X * 0.5f, pr.Size.X - 16 - Math.Max(pipsW, cropW)));
        _price.Show(_priceStatus, _priceValue, small, max);
        _price.Position = new Vector2(pr.Position.X + 8, pr.End.Y - _price.Size.Y - 14);
    }

    public void SetOwner(string name, Texture2D? portrait, int slot)
    {
        _name.Text = name;
        _owner.Texture = portrait;
        _slot = slot;
        Layout();
        QueueRedraw();
    }

    /// <summary>Shows a gift photo (thumbnail fetched from the server).</summary>
    public void SetGift(string giftId, int photoVersion, int number, string ownerName, Texture2D? ownerPortrait, int ownerSlot,
        int stealCount, bool locked, int stealLimit = 0)
    {
        bool newPhoto = giftId != _giftId || photoVersion != _version;
        _giftId = giftId;
        _version = photoVersion;
        _mode = Mode.Photo;
        _steals = stealCount;
        _limit = stealLimit;
        _number.Set("gift", Pal.Gold, number.ToString());
        _number.Visible = true;
        if (locked && !_lock.Visible && IsInsideTree()) Kit.Punch(_lock, 1.6f);
        _lock.Visible = locked;
        _prop.Visible = false;
        _camera.Visible = false;
        _note.Visible = false;
        _photo.Visible = true;
        SetOwner(ownerName, ownerPortrait, ownerSlot);
        _pips.QueueRedraw();
        if (newPhoto) Load(giftId, photoVersion);
    }

    private async void Load(string giftId, int version)
    {
        var tex = Loader is not null ? await Loader(giftId, false) : await Photos.Get(giftId, false, version);
        if (!IsInstanceValid(this) || _giftId != giftId || _version != version) return;
        if (tex is null)
        {
            // the photo may not be stored yet: retry a few times
            for (int i = 0; i < 4 && tex is null; i++)
            {
                await ToSignal(GetTree().CreateTimer(0.7), SceneTreeTimer.SignalName.Timeout);
                if (!IsInstanceValid(this) || _giftId != giftId || _version != version) return;
                tex = Loader is not null ? await Loader(giftId, false) : await Photos.Get(giftId, false, version);
            }
            if (!IsInstanceValid(this) || _giftId != giftId || _version != version) return;
        }
        _photo.Texture = tex;
    }

    public void SetWrapped(string prop, string note = "")
    {
        _mode = Mode.Wrapped;
        _priceStatus = PriceStatus.None; _priceValue = null; _price.Show(PriceStatus.None, null, false, 0);
        _giftId = null; _version = -1; _crop.Visible = false;
        _photo.Visible = false; _photo.Texture = null;
        _prop.Texture = Kit.Prop(prop);
        _prop.Visible = true;
        _camera.Visible = false;
        _number.Visible = false;
        _lock.Visible = false;
        _note.Text = note;
        _note.Visible = false;
        _steals = 0;
        _pips.QueueRedraw();
        Layout();
    }

    public void SetAwaiting(string note)
    {
        _mode = Mode.Awaiting;
        _priceStatus = PriceStatus.None; _priceValue = null; _price.Show(PriceStatus.None, null, false, 0);
        _giftId = null; _version = -1; _crop.Visible = false;
        _photo.Visible = false; _photo.Texture = null;
        _prop.Visible = false;
        _camera.Visible = true;
        _number.Visible = false;
        _lock.Visible = false;
        _note.Text = note;
        _note.Visible = true;
        Layout();
    }

    public void SetEmpty(string note)
    {
        _mode = Mode.Empty;
        _priceStatus = PriceStatus.None; _priceValue = null; _price.Show(PriceStatus.None, null, false, 0);
        _giftId = null; _version = -1; _crop.Visible = false;
        _photo.Visible = false; _photo.Texture = null;
        _prop.Visible = false;
        _camera.Visible = false;
        _number.Visible = false;
        _lock.Visible = false;
        _note.Text = note;
        _note.Visible = true;
        _steals = 0;
        _pips.QueueRedraw();
        Layout();
    }

    public override void _Notification(int what)
    {
        if (what == NotificationResized || what == NotificationReady) Layout();
    }

    private void Layout()
    {
        float w = Size.X, h = Size.Y;
        if (w < 8 || h < 8) return;
        float pad = Mathf.Clamp(w * 0.055f, 6, 14);
        float foot = Mathf.Clamp(h * 0.2f, 40, 58);
        _bg.Position = Vector2.Zero;
        _bg.Size = Size;
        var pr = new Rect2(pad, pad, w - pad * 2, h - pad * 2 - foot);
        _photo.Position = pr.Position;
        _photo.Size = pr.Size;
        _photoMat.SetShaderParameter("size", pr.Size);
        _photoMat.SetShaderParameter("radius", 10f);
        float ps = Math.Min(pr.Size.X, pr.Size.Y) * 0.92f;
        _prop.Position = pr.GetCenter() - new Vector2(ps, ps) / 2;
        _prop.Size = new Vector2(ps, ps);
        _prop.PivotOffset = _prop.Size / 2;
        float cs = Math.Min(pr.Size.X, pr.Size.Y) * 0.42f;
        _camera.Position = new Vector2(pr.GetCenter().X - cs / 2, pr.Position.Y + pr.Size.Y * 0.14f);
        _camera.Size = new Vector2(cs, cs);
        _camera.PivotOffset = _camera.Size / 2;
        _note.Position = new Vector2(pr.Position.X + 4, pr.Position.Y + pr.Size.Y * (_mode == Mode.Awaiting ? 0.56f : 0.2f));
        _note.Size = new Vector2(pr.Size.X - 8, pr.Size.Y * 0.44f);
        int noteSize = (int)Mathf.Clamp(w * 0.12f, 20, 28);
        _note.AddThemeFontSizeOverride("font_size", noteSize);
        float fy = h - pad - foot + 4;
        float os = foot - 8;
        float x = pad;
        float ms = os * 0.9f;
        _marker.Visible = _slot >= 0;
        if (_slot >= 0)
        {
            _marker.Slot = _slot;
            _marker.Position = new Vector2(x, fy + 2 + (os - ms) / 2);
            _marker.Size = new Vector2(ms, ms);
            x += ms + 4;
        }
        _owner.Position = new Vector2(x, fy + 2);
        _owner.Size = new Vector2(os, os);
        _owner.Visible = _owner.Texture is not null && w >= 190;
        _ownerMat.SetShaderParameter("size", _owner.Size);
        _ownerMat.SetShaderParameter("radius", os * 0.2f);
        if (_owner.Visible) x += os + 6;
        _name.Position = new Vector2(x, fy);
        _name.Size = new Vector2(w - pad - x, foot - 4);
        int fs = (int)Mathf.Clamp(foot * 0.5f, 24, 30);
        _name.BaseSize = fs;   // owner names shrink to fit (FitLabel, ≥ 60 %)
        float bs = Mathf.Clamp(w * 0.26f, 36, 56);
        _number.Position = new Vector2(-bs * 0.22f, -bs * 0.22f);
        _number.Size = new Vector2(bs, bs);
        _lock.Position = new Vector2(w - bs * 0.8f, -bs * 0.22f);
        _lock.Size = new Vector2(bs, bs);
        _lock.PivotOffset = _lock.Size / 2;
        float cb = bs * 0.66f;
        _crop.Position = new Vector2(pr.End.X - cb - 4, pr.End.Y - 26 - cb); // above the steal pips
        _crop.Size = new Vector2(cb, cb);
        _bonus.Position = new Vector2(w - bs * 0.8f, h - bs * 0.8f);
        _bonus.Size = new Vector2(bs, bs);
        _bonus.PivotOffset = _bonus.Size / 2;
        _pips.Position = new Vector2(pr.Position.X, pr.End.Y - 26);
        _pips.Size = new Vector2(pr.Size.X, 26);
        PlacePrice();
        QueueRedraw();
    }

    private void DrawPips()
    {
        if (_mode != Mode.Photo) return;
        int total = Math.Max(_steals, Math.Min(_limit, 6));
        if (total <= 0) return;
        total = Math.Min(total, 8);
        float r = 8, gap = 6;
        float x = _pips.Size.X - 8 - r;
        for (int i = total - 1; i >= 0; i--)
        {
            var c = new Vector2(x, _pips.Size.Y / 2 - 2);
            _pips.DrawCircle(c, r + 3, Pal.Snow, true, -1, true);
            _pips.DrawCircle(c, r + 1.5f, Pal.Ink, true, -1, true);
            _pips.DrawCircle(c, r - 1, i < _steals ? Pal.Grape : new Color("E9E1F7"), true, -1, true);
            x -= r * 2 + gap;
        }
    }

    public override void _Process(double delta)
    {
        _t += delta;
        if (_camera.Visible)
        {
            float k = 1 + 0.1f * Mathf.Sin((float)_t * 6);
            _camera.Scale = new Vector2(k, k);
        }
        if (_prop.Visible) _prop.Rotation = Mathf.Sin((float)_t * 2 + _tilt) * 0.05f;
    }

    /// <summary>Phase offset so wrapped boxes do not wobble in lockstep.</summary>
    public float Wobble { set => _tilt = value; }
}
