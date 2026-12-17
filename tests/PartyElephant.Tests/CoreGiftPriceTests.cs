using PartyElephant.Core;

namespace PartyElephant.Tests;

/// <summary>Gift price estimates in Core: post-check, exact totals, wording, and the session state (docs/GIFT_PRICE_PLAN.md).</summary>
public class CoreGiftPriceTests
{
    private static PriceCandidate C(string zh, string en, int q, int lo, int hi, double conf = 0.9) => new(zh, en, q, lo, hi, conf);

    [Fact]
    public void Totals_are_exact_sums_of_quantity_times_price_and_figures_are_kept_as_returned()
    {
        var p = GiftPricing.Build([C("馬克杯", "Mug", 1, 357, 589), C("聖誕襪", "Socks", 2, 121, 133), C("咖啡", "Coffee", 1, 1999, 2001)], "gpt-6-luna")!;
        Assert.Equal(357 + 242 + 1999, p.TotalLow);
        Assert.Equal(589 + 266 + 2001, p.TotalHigh);
        Assert.Equal(0, p.Unpriced);
        Assert.Equal("gpt-6-luna", p.Model);
        Assert.Equal(357, p.Items[0].Low);   // no rounding
        Assert.Equal(4, GiftPricing.Count(p)); // quantities count
        Assert.Equal("約 NT$2,598–2,856", GiftPricing.Total(p, "zh-TW"));
        Assert.Equal("≈ NT$2,598–2,856", GiftPricing.Total(p, "en"));
        Assert.Equal("4 件", GiftPricing.CountChip(p, "zh-TW"));
        Assert.Equal("4 items", GiftPricing.CountChip(p, "en"));
    }

    [Fact]
    public void Single_price_when_low_equals_high_and_no_count_chip_for_one_item()
    {
        var p = GiftPricing.Build([C("保溫瓶", "Thermos bottle", 1, 1280, 1280)])!;
        Assert.Equal("約 NT$1,280", GiftPricing.Total(p, "zh-TW"));
        Assert.Null(GiftPricing.CountChip(p, "en"));
        var lines = GiftPricing.Lines(p, "en", 4);
        Assert.Single(lines);                                  // one item: one line, no total
        Assert.Equal(("Thermos bottle", "NT$1,280", "item"), lines[0]);
        Assert.Equal("NT$400–600", GiftPricing.Range(400, 600));
    }

    [Fact]
    public void Dropped_items_make_the_total_a_lower_bound_and_a_not_priced_line()
    {
        var p = GiftPricing.Build([
            C("馬克杯", "Mug", 1, 400, 600),
            C("神秘小物", "Trinket", 1, 50, 80, conf: 0.3),      // unsure
            C("貼紙", "Sticker", 1, 5, 9),                        // < NT$10
            C("鑽錶", "Watch", 1, 20000, 40000),                  // > NT$30 000
            C("杯墊", "Coaster", 1, 300, 100),                    // high < low
        ])!;
        Assert.Single(p.Items);
        Assert.Equal(4, p.Unpriced);
        Assert.Equal("≥ NT$400", GiftPricing.Total(p, "en"));
        var lines = GiftPricing.Lines(p, "zh-TW", 4);
        Assert.Equal(["item", "unpriced", "total"], lines.Select(l => l.Kind));
        Assert.Equal("+4 項未估價", lines[1].Text);
        Assert.Equal(("合計", "≥ NT$400"), (lines[2].Text, lines[2].Price));
    }

    [Fact]
    public void Nothing_recognised_means_no_tag()
    {
        Assert.Null(GiftPricing.Build([]));
        Assert.Null(GiftPricing.Build(null));
        Assert.Null(GiftPricing.Build([C("?", "?", 1, 100, 200, conf: 0.1)]));
    }

    [Fact]
    public void Long_lists_are_truncated_with_plus_N_then_the_total()
    {
        var p = GiftPricing.Build(Enumerable.Range(1, 7).Select(i => C("物" + i, "Thing " + i, i == 2 ? 3 : 1, 100 * i, 100 * i + 50)))!;
        var tv = GiftPricing.Lines(p, "en", 4);
        Assert.Equal(["item", "item", "item", "item", "more", "total"], tv.Select(l => l.Kind));
        Assert.Equal("Thing 2 ×3", tv[1].Text);
        Assert.Equal("+3 more", tv[4].Text);
        var phone = GiftPricing.Lines(p, "zh-TW", 6);
        Assert.Equal("+1 項", phone[6].Text);
        Assert.Equal("合計", phone[7].Text);
        Assert.Equal(7, GiftPricing.Lines(p, "en", 7).Count(l => l.Kind == "item"));
    }

    private static (Session s, List<PlayerState> p) AtWhiteElephant(bool prices = true)
    {
        var opt = CoreKit.Options(onCreate: g => g.FixedPlace = id => id);
        var s = CoreKit.NewSession(options: opt, settings: CoreKit.Settings(1) with { WhiteElephant = true, GiftPrices = prices, JumpInSeconds = 0 });
        var players = Enumerable.Range(0, 3).Select(i => s.Join("P" + i)).ToList();
        s.Start();
        s.PlayRound();
        s.Next(); s.Next();
        Assert.Equal(Phase.WhiteElephant, s.Phase);
        return (s, players);
    }

    private static string Unwrap(Session s)
    {
        Assert.True(s.WeUnwrap(s.State.WhiteElephant!.Current!.Value));
        return s.AcceptPhoto(null)!.GiftId;
    }

    private static readonly GiftPrice Three = GiftPricing.Build([C("馬克杯", "Mug", 1, 350, 590), C("咖啡", "Coffee", 1, 199, 299), C("襪子", "Socks", 2, 120, 120)])!;

    [Fact]
    public void Price_lands_late_after_a_steal_and_a_stale_take_is_ignored_after_a_retake()
    {
        var (s, _) = AtWhiteElephant();
        var g1 = Unwrap(s);
        var gift = s.State.WhiteElephant!.Gifts[0];
        Assert.True(s.MarkGiftPricePending(g1, gift.PriceShot));
        Assert.Equal(PriceStatus.Pending, s.GetWhiteElephantView()!.Gifts[0].PriceStatus);

        // the next player steals it before the price arrives
        Assert.True(s.WeSteal(s.State.WhiteElephant.Current!.Value, g1));
        Assert.True(s.SetGiftPrice(g1, 1, Three));
        var v = s.GetWhiteElephantView()!.Gifts[0];
        Assert.Equal(PriceStatus.Ready, v.PriceStatus);
        Assert.Equal(3, v.Price!.Items.Count);
        Assert.Contains(s.DrainEvents(), e => e.Name == "giftPriced");

        // retake: the price is void and a late answer for the old take is ignored
        Assert.True(s.RequestRetake(g1));
        Assert.Equal(g1, s.AcceptPhoto(null)!.GiftId);
        Assert.Equal(2, gift.PriceShot);
        Assert.Null(gift.Price);
        Assert.Equal(PriceStatus.None, gift.PriceStatus);
        Assert.False(s.SetGiftPrice(g1, 1, Three));
        Assert.False(s.FailGiftPrice(g1, 1));
        Assert.True(s.SetGiftPrice(g1, 2, null));  // nothing recognised: ready, no tag
        Assert.Equal(PriceStatus.Ready, gift.PriceStatus);
        Assert.Null(s.GetWhiteElephantView()!.Gifts[0].Price);
    }

    [Fact]
    public void Price_after_the_exchange_goes_into_the_history_and_hide_is_kept()
    {
        var (s, _) = AtWhiteElephant();
        var ids = new List<string>();
        while (s.Phase == Phase.WhiteElephant) ids.Add(Unwrap(s));
        Assert.Equal(Phase.Finished, s.Phase);
        Assert.True(s.SetGiftPrice(ids[0], 1, Three));
        var h = s.BuildHistory().Gifts.Single(g => g.GiftId == ids[0]);
        Assert.Equal(Three.TotalLow, h.Price!.TotalLow);
        Assert.True(s.HideGiftPrice(ids[0], true));
        Assert.True(s.BuildHistory().Gifts.Single(g => g.GiftId == ids[0]).PriceHidden);
        var v = s.GetWhiteElephantView()!.Gifts.Single(g => g.GiftId == ids[0]);
        Assert.Null(v.Price);
        Assert.True(v.PriceHidden);
        Assert.Contains(s.State.WhiteElephant!.Log, l => l.Act == "priceHide");
        Assert.True(s.HideGiftPrice(ids[0], false));
        Assert.NotNull(s.GetWhiteElephantView()!.Gifts.Single(g => g.GiftId == ids[0]).Price);
    }

    [Fact]
    public void The_host_toggle_and_a_failed_self_test_turn_prices_off_in_the_views()
    {
        var (s, _) = AtWhiteElephant();
        var g1 = Unwrap(s);
        s.SetGiftPrice(g1, 1, Three);
        Assert.True(s.GetWhiteElephantView()!.GiftPrices);

        s.ChangeSettings(s.Settings with { GiftPrices = false });
        var v = s.GetWhiteElephantView()!;
        Assert.False(v.GiftPrices);
        Assert.Null(v.Gifts[0].Price);
        Assert.Equal(PriceStatus.None, v.Gifts[0].PriceStatus);
        s.ChangeSettings(s.Settings with { GiftPrices = true });
        Assert.NotNull(s.GetWhiteElephantView()!.Gifts[0].Price);

        s.SetGiftPricesOff("selfTest");
        v = s.GetWhiteElephantView()!;
        Assert.False(v.GiftPrices);
        Assert.Equal("selfTest", v.PriceOff);
        Assert.False(s.GiftPricesActive);
        s.SetGiftPricesOff(null);
        Assert.True(s.GiftPricesActive);
    }

    [Fact]
    public void Prices_are_on_by_default_and_old_settings_files_turn_them_on()
    {
        Assert.True(new GameSettings().GiftPrices);
        var old = System.Text.Json.JsonSerializer.Deserialize<GameSettings>("{\"rounds\":3}", CoreJson.Options)!;
        Assert.True(old.GiftPrices);
        Assert.Equal("gpt-6.1-terra", old.Normalized().GiftPriceModel);   // the benchmark default
        Assert.Equal("low", (old with { GiftPriceEffort = "bogus" }).Normalized().GiftPriceEffort);
        Assert.Equal("gpt-6-luna", (old with { GiftPriceModel = "gpt-6-luna" }).Normalized().GiftPriceModel);
        Assert.Equal("gpt-6.1-terra", (old with { GiftPriceModel = "a b;rm" }).Normalized().GiftPriceModel);
    }

    [Fact]
    public void A_saved_session_keeps_the_price()
    {
        var (s, _) = AtWhiteElephant();
        var g1 = Unwrap(s);
        s.SetGiftPrice(g1, 1, Three);
        var back = Session.FromJson(s.ToJson("t"), CoreKit.Options());
        var g = back.State.WhiteElephant!.Gifts[0];
        Assert.Equal(PriceStatus.Ready, g.PriceStatus);
        Assert.Equal(Three.TotalHigh, g.Price!.TotalHigh);
        Assert.Equal("Socks", g.Price.Items[2].NameEn);
    }
}
