using System;
using System.Collections.Generic;
using System.Threading;
using Godot;
using PartyElephant.Core;
using PartyElephant.Core.Broadcast;
using PartyElephant.Game.Commentary;
using PartyElephant.Game.Ui;

namespace PartyElephant.Game.Screens;

/// <summary>
/// The model endpoints of the live broadcast (plan 4.11): three slots (Anthropic Messages, OpenAI Responses, the GPU speech
/// server), each with an on/off switch, address, model, reasoning, an API key (stored encrypted for this Windows user, shown
/// only as set or not set) and a Test button; which slot writes banter and which does research; and the one-time
/// "Import from Rushiamy" button. Everything is saved at once to <c>endpoints.json</c>.
/// </summary>
public sealed partial class EndpointsDialog : Control
{
    private sealed class Card
    {
        public string Id = "";
        public CandyToggle On = null!;
        public LineEdit Address = null!, Model = null!, Key = null!;
        public Action<int> Reason = _ => { };
        public Label KeyState = null!, Status = null!;
        public CandyButton Test = null!;
        public Control ReasonRow = null!, ModelRow = null!;
        public CancellationTokenSource? Cts;
    }

    private readonly Dictionary<string, Card> _cards = new();
    private Action<int> _banterSel = _ => { }, _researchSel = _ => { }, _giftSel = _ => { }, _giftEffortSel = _ => { };
    private LineEdit _giftModel = null!;
    private Label _importNote = null!, _routeNote = null!;
    private ResearchRow _research = null!;
    private static string T(string k) => I18n.T(k);
    private static EndpointStore Store => EndpointService.Store;
    private readonly Modal _modal;

    private EndpointsDialog(Modal m) { _modal = m; }

    public static void Open(Node host)
    {
        var m = Modal.Show(host, T("endpoints.title"), Pal.Tangerine.Darker(0.08f), 1780);
        var d = new EndpointsDialog(m);
        d.Build(m);
        m.AddChild(d);       // lives and dies with the modal (frees its tests when closed)
        d.Visible = false;
        d.Refresh();
    }

    public override void _Ready()
    {
        // test hook: --settings-endpoints-test presses every Test button a second after the dialog opened
        if (Args.Has("settings-endpoints-test"))
            GetTree().CreateTimer(1.0).Timeout += () => { foreach (var c in _cards.Values) RunTest(c); };
    }

    public override void _ExitTree()
    {
        foreach (var c in _cards.Values) c.Cts?.Cancel();
    }

    private void Build(Modal m)
    {
        m.Body.AddThemeConstantOverride("separation", 8);
        m.Body.AddChild(Kit.Wrap(T("endpoints.intro"), 26, Pal.InkSoft));
        var cols = Kit.H(18);
        cols.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        foreach (var id in new[] { SlotIds.OpenAi, SlotIds.Anthropic, SlotIds.Gpu }) cols.AddChild(MakeCard(id));
        m.Body.AddChild(cols);

        // which slot writes banter and which does research
        var names = new[] { T("endpoints.openai.name"), T("endpoints.anthropic.name") };
        var (bRow, bSel) = Widgets.Segmented(names, 0, i => Store.Update(c => c with { BanterSlot = i == 0 ? SlotIds.OpenAi : SlotIds.Anthropic }), 26);
        var (rRow, rSel) = Widgets.Segmented(names, 1, i => Store.Update(c => c with { ResearchSlot = i == 0 ? SlotIds.OpenAi : SlotIds.Anthropic }), 26);
        _banterSel = bSel; _researchSel = rSel;
        m.Body.AddChild(Kit.H(16, Kit.Text(T("endpoints.banterBy"), 28, Pal.Ink, true), bRow, Kit.Spacer(24, 0), Kit.Text(T("endpoints.researchBy"), 28, Pal.Ink, true), rRow));
        _routeNote = Kit.Wrap("", 24, Pal.InkSoft);
        _research = new ResearchRow();
        // gift price lookups: provider (Codex harness here, a text slot, or the online service), model, effort
        var giftNames = new[] { T("endpoints.gift.codex"), T("endpoints.openai.name"), T("endpoints.anthropic.name"), T("endpoints.gift.online") };
        var (gRow, gSel) = Widgets.Segmented(giftNames, 0, i => Store.Update(c => c with
            { GiftPrice = c.GiftPrice with { Provider = GiftPriceProviders.All[Math.Clamp(i, 0, 3)] } }), 26);
        _giftSel = gSel;
        _giftModel = new LineEdit { MaxLength = 64, SelectAllOnFocus = true, PlaceholderText = T("endpoints.modelHint") }.Expand();
        _giftModel.AddThemeFontSizeOverride("font_size", 24);
        _giftModel.CustomMinimumSize = new Vector2(320, 0);
        void SaveGiftModel() => Store.Update(c => c with { GiftPrice = c.GiftPrice with { Model = _giftModel.Text.Trim() } });
        _giftModel.TextSubmitted += _ => SaveGiftModel();
        _giftModel.FocusExited += SaveGiftModel;
        var efforts = new[] { "minimal", "low", "medium", "high" };
        var (eRow, eSel) = Widgets.Segmented([T("endpoints.gift.minimal"), T("endpoints.r.low"), T("endpoints.r.medium"), T("endpoints.r.high")], 1,
            i => Store.Update(c => c with { GiftPrice = c.GiftPrice with { Effort = efforts[Math.Clamp(i, 0, 3)] } }), 26);
        _giftEffortSel = eSel;
        m.Body.AddChild(Kit.H(16, Kit.Text(T("endpoints.gift.by"), 28, Pal.Ink, true), gRow,
            Kit.Text(T("endpoints.model"), 28, Pal.Ink, true), _giftModel, eRow));
        m.Body.AddChild(Kit.Wrap(T("endpoints.gift.note"), 24, Pal.InkSoft));
        m.Body.AddChild(_routeNote);
        m.Body.AddChild(_research);

        var import = new CandyButton(T("endpoints.import"), Candy.Ice, 26, "refresh", Import);
        _importNote = Kit.Wrap(T("endpoints.importNote"), 24, Pal.InkSoft);
        _importNote.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        m.Body.AddChild(Kit.H(14, import, _importNote));

        m.Buttons.AddChild(new CandyButton(T("common.close"), Candy.Neutral, 30, "back", m.Close) { ClickSfx = "ui_back" });
        Store.Changed += OnStoreChanged;
        m.Closed += () => Store.Changed -= OnStoreChanged;
    }

    private void OnStoreChanged() => CallDeferred(nameof(Refresh));

    private Control MakeCard(string id)
    {
        var c = new Card { Id = id };
        _cards[id] = c;
        bool gpu = id == SlotIds.Gpu;
        var box = PanelBox.Cream(Pattern.None);
        box.SetPad(18, 16, 18, 16);
        box.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var v = Kit.V(6);
        box.AddChild(v);

        c.On = new CandyToggle(false, on => { Save(c); });
        var title = Kit.Text(T($"endpoints.{id}.name"), 32, Pal.Ink, true);
        title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        v.AddChild(Kit.H(10, title, c.On));
        v.AddChild(Kit.Wrap(T($"endpoints.{id}.blurb"), 22, Pal.InkSoft));

        c.Address = Field(c, gpu ? T("endpoints.gpu.addressHint") : T("endpoints.addressHint"), false);
        v.AddChild(Labelled(T("endpoints.address"), c.Address));
        c.Model = Field(c, T("endpoints.modelHint"), false);
        c.ModelRow = Labelled(T("endpoints.model"), c.Model);
        v.AddChild(c.ModelRow);
        var (rr, rs) = Widgets.Segmented([T("endpoints.r.off"), T("endpoints.r.low"), T("endpoints.r.medium"), T("endpoints.r.high")], 1,
            i => { Save(c, i); }, 22);
        c.Reason = rs;
        c.ReasonRow = Labelled(T("endpoints.reasoning"), rr);
        v.AddChild(c.ReasonRow);
        c.ModelRow.Visible = c.ReasonRow.Visible = !gpu;

        c.Key = Field(c, T("endpoints.keyHint"), true);
        c.Key.Secret = true;
        c.KeyState = Kit.Text("", 22, Pal.InkSoft, true);
        var clear = new CandyButton(T("endpoints.keyClear"), Candy.Neutral, 20, "back", () => { Store.SetKey(id, null); c.Key.Text = ""; }) { ClickSfx = "ui_back" };
        v.AddChild(Labelled(T("endpoints.key"), Kit.H(8, c.Key, clear)));
        v.AddChild(c.KeyState);

        c.Test = new CandyButton(T("endpoints.test"), Candy.Ice, 26, "refresh", () => RunTest(c));
        c.Status = Kit.Wrap("", 24, Pal.InkSoft);
        c.Status.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        v.AddChild(Kit.H(10, c.Test, c.Status));
        return box;
    }

    private LineEdit Field(Card c, string hint, bool isKey)
    {
        var e = new LineEdit { MaxLength = isKey ? 400 : 200, SelectAllOnFocus = true, PlaceholderText = hint }.Expand();
        e.AddThemeFontSizeOverride("font_size", 24);
        if (isKey) { e.TextSubmitted += _ => SaveKey(c); e.FocusExited += () => SaveKey(c); }
        else { e.TextSubmitted += _ => Save(c); e.FocusExited += () => Save(c); }
        return e;
    }

    private static Control Labelled(string label, Control ctl)
    {
        var l = Kit.Text(label, 24, Pal.Ink, true);
        return Kit.V(2, l, ctl);
    }

    /// <summary>Saves what the card shows (the reasoning index is given when a segment was pressed).</summary>
    private void Save(Card c, int? reasoning = null)
    {
        string? address = string.IsNullOrWhiteSpace(c.Address.Text) ? null : c.Address.Text.Trim();
        string? model = string.IsNullOrWhiteSpace(c.Model.Text) ? null : c.Model.Text.Trim();
        bool on = c.On.ButtonPressed;
        if (c.Id == SlotIds.Gpu)
        {
            Store.Update(x => x with { Gpu = x.Gpu with { Enabled = on } });
            if (address != Store.Config.Gpu.Address) EndpointService.SetGpuAddress(address);
            return;
        }
        Store.Update(x => x.With(c.Id, x.Slot(c.Id) with
        {
            Enabled = on, Address = address, Model = model,
            Reasoning = reasoning is { } i ? Reasoning.All[Math.Clamp(i, 0, 3)] : x.Slot(c.Id).Reasoning,
        }));
    }

    private void SaveKey(Card c)
    {
        string text = c.Key.Text;
        if (string.IsNullOrWhiteSpace(text)) return;
        Store.SetKey(c.Id, text);
        c.Key.Text = "";                  // the key is never shown again, only "set"
        AudioService.Sfx("ui_click");
    }

    private static string StatusText(ModelFailure f, long ms) => f switch
    {
        ModelFailure.None => T("endpoints.t.ok").Replace("{s}", (ms / 1000.0).ToString("0.0")),
        ModelFailure.NotConfigured => T("endpoints.t.notConfigured"),
        ModelFailure.Unauthorized => T("endpoints.t.unauthorized"),
        ModelFailure.NotFound => T("endpoints.t.notFound"),
        ModelFailure.RateLimited => T("endpoints.t.rateLimited"),
        ModelFailure.Timeout => T("endpoints.t.timeout"),
        ModelFailure.Network => T("endpoints.t.network"),
        ModelFailure.Server => T("endpoints.t.server"),
        _ => T("endpoints.t.badReply"),
    };

    private async void RunTest(Card c)
    {
        c.Cts?.Cancel();
        var cts = c.Cts = new CancellationTokenSource();
        if (!string.IsNullOrWhiteSpace(c.Key.Text)) SaveKey(c);
        Save(c);
        c.Status.Text = T("endpoints.t.testing");
        c.Status.AddThemeColorOverride("font_color", Pal.InkSoft);
        c.Test.SetDisabled(true);
        var r = await EndpointTester.TestAsync(Store, c.Id, EndpointService.Http, cts.Token);
        if (!IsInsideTree() || cts.IsCancellationRequested) return;
        c.Test.SetDisabled(false);
        c.Status.Text = StatusText(r.Failure, r.Millis);
        c.Status.AddThemeColorOverride("font_color", r.Ok ? Pal.DeepPine : Pal.Berry);
        AudioService.Sfx(r.Ok ? "ui_click" : "ui_error");
    }

    private void Import()
    {
        var r = Store.ImportFromRushiamy();
        string text;
        if (!r.FileFound || !r.Any) text = T("endpoints.i.none");
        else
        {
            text = T("endpoints.i.done").Replace("{n}", r.Slots.Count.ToString()).Replace("{k}", r.KeysCopied.Count.ToString());
            if (r.KeysUnreadable.Count > 0) text += " " + T("endpoints.i.keyProblem");
            if (r.AddressRejected.Count > 0) text += " " + T("endpoints.i.addressProblem");
        }
        _importNote.Text = text;
        _importNote.AddThemeColorOverride("font_color", r.Any ? Pal.DeepPine : Pal.Berry);
        AudioService.Sfx(r.Any ? "ui_click" : "ui_error");
    }

    /// <summary>Shows the store's state in the widgets; the field being edited is left alone.</summary>
    public void Refresh()
    {
        var cfg = Store.Config;
        foreach (var (id, c) in _cards)
        {
            var s = cfg.Slot(id);
            c.On.SetOn(s.Enabled);
            if (!c.Address.HasFocus()) c.Address.Text = s.Address ?? "";
            if (!c.Model.HasFocus()) c.Model.Text = s.Model ?? "";
            c.Reason(Math.Max(0, Array.IndexOf(Reasoning.All, s.Reasoning)));
            c.KeyState.Text = s.HasKey ? T("endpoints.keySet") : T("endpoints.keyNotSet");
            c.KeyState.AddThemeColorOverride("font_color", s.HasKey ? Pal.DeepPine : Pal.InkSoft);
        }
        _giftSel(Math.Max(0, Array.IndexOf(GiftPriceProviders.All, cfg.GiftPrice.Provider)));
        if (!_giftModel.HasFocus()) _giftModel.Text = cfg.GiftPrice.Model;
        _giftEffortSel(Math.Max(0, Array.IndexOf(new[] { "minimal", "low", "medium", "high" }, cfg.GiftPrice.Effort)));
        _banterSel(cfg.BanterSlot == SlotIds.OpenAi ? 0 : 1);
        _researchSel(cfg.ResearchSlot == SlotIds.OpenAi ? 0 : 1);
        _routeNote.Text = cfg.BanterWriter() is null ? T("endpoints.banterNone") : T("endpoints.privacy");
        if (GameClient.Instance.Session?.Settings is { } st) _research.Refresh(st);
    }
}
