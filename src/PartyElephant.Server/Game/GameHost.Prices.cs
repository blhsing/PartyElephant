using PartyElephant.Core;
using PartyElephant.Server.Hosting;
using PartyElephant.Server.Persistence;
using PartyElephant.Server.Photos;

namespace PartyElephant.Server.Game;

// Gift price estimates (docs/GIFT_PRICE_PLAN.md): every unwrapped (or retaken) gift photo is queued for an AI price
// lookup; results land whenever they are ready, also after a steal, after the exchange (history) or in a later game.
public sealed partial class GameHost
{
    private GiftPriceQueue? _pricer;
    private bool? _lastGiftPrices;

    /// <summary>Gift price queue (null: off). Results are posted back to the loop thread.</summary>
    public GiftPriceQueue? Pricer
    {
        get => _pricer;
        set
        {
            _pricer = value;
            if (value is not null) value.Completed += r => Post(() => OnPriceDone(r));
        }
    }

    private GiftPriceQueue CreatePricer(ServerOptions options, DataStore data, PhotoStore photos, ILogger log)
    {
        string root = Path.Combine(data.Root, "gift-price");
        if (options.FakePrices) return new GiftPriceQueue(new FakeGiftPricer(), photos, root, log);
        var codex = NodeGiftPricer.Locate(options, Path.Combine(root, "work"), log);
        log.LogInformation("Gift prices: node {Node}, script {Script}, codex {Codex}", codex.Node ?? "-", codex.Script ?? "-", codex.CodexExe() ?? "-");
        // the provider is the host menu's model settings (endpoints.json beside settings.json), re-read per lookup
        var store = new PartyElephant.Core.Broadcast.EndpointStore(Path.Combine(data.Root, "endpoints.json"),
            new PartyElephant.Core.Broadcast.DpapiKeyProtector());
        var pricer = new ConfiguredGiftPricer(store, codex,
            () => Session.Settings.EffectiveOnlineServiceUrl, () => HostKey?.Get(), log);
        log.LogInformation("Gift prices provider {Provider} model {Model} effort {Effort}",
            store.Config.GiftPrice.Provider, store.Config.GiftPrice.Model, store.Config.GiftPrice.Effort);
        return new GiftPriceQueue(pricer, photos, root, log);
    }

    /// <summary>Queue the lookup of a gift's current photo take (after an unwrap or a retake).</summary>
    private void QueuePrice(string giftId)
    {
        if (_pricer is null || !Session.GiftPricesActive) return;
        var g = Session.State.WhiteElephant?.Gifts.FirstOrDefault(x => x.Id == giftId);
        if (g is null) return;
        _pricer.Cancel(giftId);
        Session.MarkGiftPricePending(giftId, g.PriceShot);
        // model and effort from the host menu's model settings when the configured pricer is in use (cache key included)
        var s = _pricer.Settings;
        _pricer.Enqueue(giftId, g.PriceShot, s?.Model ?? Session.Settings.GiftPriceModel, s?.Effort ?? Session.Settings.GiftPriceEffort, Session.State.GameId);
    }

    /// <summary>Queue every gift of this game that has no price yet (in unwrap order): after a restore, when the host
    /// switches prices on or retries.</summary>
    private void RequeuePrices(bool includeFailed)
    {
        if (_pricer is null || !Session.GiftPricesActive) return;
        foreach (var g in (Session.State.WhiteElephant?.Gifts ?? []).OrderBy(g => g.Number).ToList())
            if (g.PriceStatus is PriceStatus.None or PriceStatus.Pending || (includeFailed && g.PriceStatus == PriceStatus.Failed))
                QueuePrice(g.Id);
    }

    /// <summary>The start-up self-test (white elephant start, restore, host retry): cheap file checks, no model call.
    /// On failure prices are off for this game (host-only note on the TV).</summary>
    private bool PriceSelfTest()
    {
        if (!Session.Settings.GiftPrices || Session.State.WhiteElephant is null) return false;
        var problem = _pricer is null ? "price.off" : _pricer.SelfTest();
        if (problem is not null)
        {
            _log.LogWarning("Gift prices off for this game: self-test failed ({Problem})", problem);
            _pricer?.CancelAll();
            Session.SetGiftPricesOff("selfTest");
            BroadcastDisplays(new { t = "event", name = "priceProblem", data = new { problem } });
            return false;
        }
        Session.SetGiftPricesOff(null);
        return true;
    }

    /// <summary>Host: retry prices after a failed self-test (or re-run failed lookups).</summary>
    private bool RetryPrices()
    {
        if (!PriceSelfTest()) return false;
        RequeuePrices(includeFailed: true);
        return true;
    }

    /// <summary>Settings changed: the host switched prices off (cancel) or on (self-test, then queue what is missing).</summary>
    private void OnPriceSettingMaybeChanged()
    {
        bool on = Session.Settings.GiftPrices;
        if (_lastGiftPrices == on) return;
        bool first = _lastGiftPrices is null;
        _lastGiftPrices = on;
        if (first) return;
        if (!on) { _pricer?.CancelAll(); return; }
        if (Session.State.WhiteElephant is not null) RetryPrices();
    }

    private void OnPriceDone(PriceJobResult r)
    {
        var g = Session.State.WhiteElephant?.Gifts.FirstOrDefault(x => x.Id == r.GiftId);
        if (g is not null)
        {
            if (r.Failed) Session.FailGiftPrice(r.GiftId, r.Shot);
            else Session.SetGiftPrice(r.GiftId, r.Shot, r.Price);
            return;
        }
        if (r.Failed || r.Price is null) return;
        // The game moved on (new game / load) before this lookup finished: put it into that game's history record.
        var price = r.Price;
        UpdateHistoryGift(GameIdOfGift(r.GiftId), r.GiftId, h => h.Price is null ? h with { Price = price } : null);
    }

    /// <summary>Host: hide or show one gift's price; a gift of an earlier game is changed in its history file.</summary>
    private bool HideGiftPrice(string? giftId, bool hide, string? gameId)
    {
        if (giftId is null) return false;
        gameId ??= GameIdOfGift(giftId);
        var s = Session;
        if (gameId == s.State.GameId && s.State.WhiteElephant?.Gifts.Any(g => g.Id == giftId) == true) return s.HideGiftPrice(giftId, hide);
        return UpdateHistoryGift(gameId, giftId, g => g with { PriceHidden = hide });
    }
}
