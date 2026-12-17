using System.Diagnostics;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using PartyElephant.Core;
using PartyElephant.Server.Contracts;
using PartyElephant.Server.Game;
using PartyElephant.Server.Hosting;
using PartyElephant.Server.Persistence;
using PartyElephant.Server.Photos;
using SkiaSharp;

namespace PartyElephant.Tests;

/// <summary>The gift price queue and its wiring into the LAN server, with a fake pricer (docs/GIFT_PRICE_PLAN.md).</summary>
public sealed class ServerGiftPriceTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "pe_price_tests", Guid.NewGuid().ToString("N"));
    private readonly List<IDisposable> _dispose = [];
    public void Dispose()
    {
        foreach (var d in _dispose) d.Dispose();
        try { Directory.Delete(_dir, true); } catch { }
    }

    private static byte[] Jpeg(int w, int h, byte shade = 200)
    {
        using var bmp = new SKBitmap(w, h);
        using (var c = new SKCanvas(bmp)) c.Clear(new SKColor(shade, 230, 220));
        using var img = SKImage.FromBitmap(bmp);
        return img.Encode(SKEncodedImageFormat.Jpeg, 90).ToArray();
    }

    private (GiftPriceQueue q, FakeGiftPricer f, PhotoStore photos) Queue(int concurrency = 2, TimeSpan? timeout = null)
    {
        var photos = new PhotoStore(new DataStore(_dir));
        var f = new FakeGiftPricer { Delay = TimeSpan.FromMilliseconds(150) };
        var q = new GiftPriceQueue(f, photos, Path.Combine(_dir, "gift-price"), NullLogger.Instance, concurrency)
        { Timeout = timeout ?? TimeSpan.FromSeconds(90), CropWait = TimeSpan.Zero };
        _dispose.Add(q);
        return (q, f, photos);
    }

    private static void AddPhoto(PhotoStore photos, string id, byte shade = 200) => photos.Write(id, PhotoStore.Prepare(Jpeg(1600, 1200, shade))!);

    private static List<PriceJobResult> Collect(GiftPriceQueue q)
    {
        var list = new List<PriceJobResult>();
        q.Completed += r => { lock (list) list.Add(r); };
        return list;
    }

    private static void Wait(Func<bool> cond, int ms = 10_000)
    {
        var sw = Stopwatch.StartNew();
        while (!cond()) { Assert.True(sw.ElapsedMilliseconds < ms, "timed out"); Thread.Sleep(5); }
    }

    [Fact]
    public void Jobs_run_in_unwrap_order_two_at_a_time()
    {
        var (q, f, photos) = Queue();
        var done = Collect(q);
        f.Hold = new TaskCompletionSource();
        for (int i = 1; i <= 5; i++) AddPhoto(photos, $"g-{i}", (byte)(i * 30));
        for (int i = 1; i <= 5; i++) q.Enqueue($"g-{i}", 1, "gpt-6-luna", "low", "g");
        Wait(() => f.Calls == 2);
        Thread.Sleep(300);
        Assert.Equal(2, f.Calls);                    // a third job waits for a free slot
        f.Hold.SetResult();
        Wait(() => { lock (done) return done.Count == 5; });
        Assert.Equal(2, f.MaxConcurrent);
        var order = done.Select(r => r.GiftId).ToList();
        Assert.Equal(["g-1", "g-2"], order.Take(2).Order());
        Assert.Equal(["g-3", "g-4"], order.Skip(2).Take(2).Order());
        Assert.Equal("g-5", order[4]);
        Assert.All(done, r => { Assert.False(r.Failed); Assert.Equal(3, r.Price!.Items.Count); });
        Assert.Equal(350 + 199 + 240, done[0].Price!.TotalLow);
        Assert.Equal(590 + 299 + 240, done[0].Price!.TotalHigh);
        // every image is ≤ 1024 px and deleted after the call
        Assert.Empty(Directory.GetFiles(Path.Combine(_dir, "gift-price", "img")));
        Assert.True(File.Exists(Path.Combine(_dir, "gift-price", "live", "g.jsonl")));
    }

    [Fact]
    public void A_retake_cancels_the_old_job_and_only_the_new_take_reports()
    {
        var (q, f, photos) = Queue(concurrency: 1);
        f.Hold = new TaskCompletionSource();
        var done = Collect(q);
        AddPhoto(photos, "g-1");
        q.Enqueue("g-1", 1, "m", "low", "g");
        Wait(() => f.Calls == 1);                  // running
        AddPhoto(photos, "g-1", 90);                // retake photo
        q.Enqueue("g-1", 2, "m", "low", "g");      // cancels the running take 1
        f.Hold.SetResult();
        Wait(() => { lock (done) return done.Count == 1; });
        Thread.Sleep(300);
        Assert.Single(done);
        Assert.Equal(2, done[0].Shot);
        Assert.Equal(2, f.Calls);
    }

    [Fact]
    public void Timeout_fails_the_job_and_capacity_is_retried_once()
    {
        var (q, f, photos) = Queue(timeout: TimeSpan.FromMilliseconds(100));
        f.Delay = TimeSpan.FromSeconds(5);
        var done = Collect(q);
        AddPhoto(photos, "g-1");
        q.Enqueue("g-1", 1, "m", "low", "g");
        Wait(() => { lock (done) return done.Count == 1; });
        Assert.True(done[0].Failed);
        Assert.Equal("timeout", done[0].Error);
        Assert.Equal(1, f.Calls);                   // a timeout is not retried

        var (q2, f2, photos2) = Queue();
        int n = 0;
        f2.Delay = TimeSpan.Zero;
        f2.Answer = _ => Interlocked.Increment(ref n) == 1 ? PriceLookup.Fail("capacity", "Selected model is at capacity") : new PriceLookup(true, FakeGiftPricer.ThreeItems);
        var done2 = Collect(q2);
        AddPhoto(photos2, "h-1");
        q2.Enqueue("h-1", 1, "m", "low", "h");
        Wait(() => { lock (done2) return done2.Count == 1; });
        Assert.False(done2[0].Failed);
        Assert.Equal(2, f2.Calls);
    }

    [Fact]
    public void Same_image_model_and_effort_are_answered_from_the_cache()
    {
        var (q, f, photos) = Queue();
        f.Delay = TimeSpan.Zero;
        var done = Collect(q);
        AddPhoto(photos, "g-1");
        q.Enqueue("g-1", 1, "m", "low", "g");
        Wait(() => { lock (done) return done.Count == 1; });
        q.Enqueue("g-1", 2, "m", "low", "g");
        Wait(() => { lock (done) return done.Count == 2; });
        Assert.Equal(1, f.Calls);
        Assert.Equal(done[0].Price!.TotalLow, done[1].Price!.TotalLow);
        q.Enqueue("g-1", 3, "m", "medium", "g");   // another effort: a new call
        Wait(() => { lock (done) return done.Count == 3; });
        Assert.Equal(2, f.Calls);
    }

    [Fact]
    public void The_price_mjs_answer_is_parsed_and_post_checked_again()
    {
        var ok = NodeGiftPricer.Parse("""{"ok":true,"items":[{"nameZh":"保溫瓶","nameEn":"Thermos","quantity":1,"lowTwd":800,"highTwd":1200,"confidence":0.8}],"dropped":[{"nameZh":"?","nameEn":"?","quantity":1,"lowTwd":5,"highTwd":8,"confidence":0.9}],"unpriced":1,"totalLow":800,"totalHigh":1200}""");
        Assert.True(ok.Ok);
        var p = GiftPricing.Build(ok.Items)!;
        Assert.Single(p.Items);
        Assert.Equal(1, p.Unpriced);
        Assert.Equal("≥ NT$800", GiftPricing.Total(p, "en"));
        var bad = NodeGiftPricer.Parse("""{"ok":false,"kind":"capacity","error":"at capacity"}""");
        Assert.False(bad.Ok);
        Assert.Equal("capacity", bad.Kind);
        Assert.Equal("schema", NodeGiftPricer.Parse("{oops").Kind);
    }

    /// <summary>Opt-in (PE_REAL_PRICE=1, this laptop only: portable Node, codex.exe and a Codex login): one real lookup of a
    /// drawn red mug through NodeGiftPricer → price.mjs → codex exec. About 30 s.</summary>
    [Fact]
    public async Task Real_pricer_answers_through_node_and_codex_when_asked()
    {
        if (Environment.GetEnvironmentVariable("PE_REAL_PRICE") != "1") return;
        var p = NodeGiftPricer.Locate(new ServerOptions(), Path.Combine(_dir, "work"), NullLogger.Instance);
        Assert.Null(p.Check());
        using var bmp = new SKBitmap(800, 800);
        using (var c = new SKCanvas(bmp))
        {
            c.Clear(new SKColor(240, 236, 228));
            using var paint = new SKPaint { Color = new SKColor(200, 40, 40), IsAntialias = true };
            c.DrawRoundRect(new SKRect(250, 250, 520, 620), 30, 30, paint);
            using var handle = new SKPaint { Color = new SKColor(200, 40, 40), IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 40 };
            c.DrawOval(new SKRect(470, 330, 640, 520), handle);
        }
        Directory.CreateDirectory(_dir);
        var img = Path.Combine(_dir, "mug.jpg");
        using (var data = SKImage.FromBitmap(bmp).Encode(SKEncodedImageFormat.Jpeg, 85)) File.WriteAllBytes(img, data.ToArray());
        var r = await p.PriceAsync(img, "gpt-6.1-terra", "low", TimeSpan.FromSeconds(90), CancellationToken.None);
        Assert.True(r.Ok, $"{r.Kind}: {r.Error}");
        File.WriteAllText(Path.Combine(Path.GetTempPath(), "pe_real_price.json"), r.Log ?? "");
    }

    // ------------------------------------------------------------------ the LAN server

    private (GameHost host, ServerFakeDisplay d, FakeGiftPricer f) AtWhiteElephant(string? problem = null, int players = 2)
    {
        var data = new DataStore(_dir);
        data.SaveSettings(CoreKit.Settings(1) with { JumpInSeconds = 0 });
        var photos = new PhotoStore(data);
        var t = new ServerFakeTransport();
        var host = new GameHost(new ServerOptions { DataDir = _dir, NoNetwork = true, Fresh = true }, data, photos,
            NullLogger.Instance, () => [t], new NullNetworkControl(), CoreKit.Options(durationTicks: 20));
        var f = new FakeGiftPricer { Delay = TimeSpan.FromMilliseconds(50), Problem = problem };
        var q = new GiftPriceQueue(f, photos, Path.Combine(_dir, "gift-price"), NullLogger.Instance) { CropWait = TimeSpan.Zero };
        _dispose.Add(q);
        host.Pricer = q;
        var d = new ServerFakeDisplay();
        host.AddDisplay(d);
        foreach (var n in new[] { "a", "b", "c" }.Take(players))
        {
            host.OnConnected("fake:" + n, new PhoneLinkInfo("relay", null, null));
            host.OnMessage("fake:" + n, JsonSerializer.SerializeToElement(new { t = "hello", playerKey = n, name = n, avatarId = n, lang = "en" }));
        }
        host.Step(0);
        host.Session.Start(); host.Session.ForceStart();
        for (int i = 0; i < 2000 && host.Session.Phase != Phase.RoundResults; i++) host.Step(1);
        host.Session.Next(); host.Session.Next();
        host.Step(0);
        Assert.Equal(Phase.WhiteElephant, host.Session.Phase);
        return (host, d, f);
    }

    private static void Upload(GameHost host, string conn, string upId, byte shade = 200) =>
        host.OnMessage(conn, JsonSerializer.SerializeToElement(new { t = "photo", upId, seq = 0, last = true, data = Convert.ToBase64String(Jpeg(800, 600, shade)) }));

    private static void StepUntil(GameHost host, Func<bool> cond)
    {
        var sw = Stopwatch.StartNew();
        while (!cond()) { Assert.True(sw.ElapsedMilliseconds < 10_000, "timed out"); host.Step(1); Thread.Sleep(1); }
    }

    private static GiftView View(GameHost host, int i = 0) => host.Session.GetWhiteElephantView()!.Gifts[i];

    [Fact]
    public void An_unwrapped_gift_shows_pricing_then_its_price_on_the_tv_and_phones()
    {
        var (host, d, _) = AtWhiteElephant();
        var we = host.Session.State.WhiteElephant!;
        Assert.True(host.Session.WeUnwrap(we.Current!.Value));
        Upload(host, "fake:a", "u1");
        StepUntil(host, () => we.Gifts.Count == 1);
        Assert.Equal(PriceStatus.Pending, View(host).PriceStatus);
        StepUntil(host, () => View(host).PriceStatus == PriceStatus.Ready);
        var p = View(host).Price!;
        Assert.Equal(3, p.Items.Count);
        Assert.Equal(4, GiftPricing.Count(p));
        Assert.Contains(d.Of("event"), e => e.GetProperty("name").GetString() == "giftPriced");
        var session = d.Of("session").Last().GetProperty("view").GetProperty("whiteElephant");
        Assert.True(session.GetProperty("giftPrices").GetBoolean());
        Assert.Equal(789, session.GetProperty("gifts")[0].GetProperty("price").GetProperty("totalLow").GetInt32());
    }

    [Fact]
    public void Host_hides_a_price_and_switching_prices_off_cancels_then_on_requeues()
    {
        var (host, d, f) = AtWhiteElephant(players: 3);
        var we = host.Session.State.WhiteElephant!;
        host.Session.WeUnwrap(we.Current!.Value);
        Upload(host, "fake:a", "u1");
        StepUntil(host, () => we.Gifts.Count == 1 && View(host).PriceStatus == PriceStatus.Ready);
        var gid = we.Gifts[0].Id;
        host.OnDisplayMessage(d, JsonSerializer.Serialize(new { t = "host", cmd = "giftPriceHide", giftId = gid, hide = true }));
        host.Step(0);
        Assert.True(d.Reply("giftPriceHide").GetProperty("ok").GetBoolean());
        Assert.Null(View(host).Price);
        Assert.True(View(host).PriceHidden);

        // off: the next unwrap is not looked up; on again: it is queued and priced
        f.Hold = new TaskCompletionSource();
        host.Session.ChangeSettings(host.Session.Settings with { GiftPrices = false });
        host.Step(0);
        host.Session.WeUnwrap(we.Current!.Value);
        Upload(host, "fake:b", "u2", 90);
        StepUntil(host, () => we.Gifts.Count == 2);
        host.Step(1);
        Assert.Equal(PriceStatus.None, we.Gifts[1].PriceStatus);
        int calls = f.Calls;
        host.Session.ChangeSettings(host.Session.Settings with { GiftPrices = true });
        host.Step(0);
        Assert.Equal(PriceStatus.Pending, View(host, 1).PriceStatus);
        f.Hold.SetResult();
        StepUntil(host, () => View(host, 1).PriceStatus == PriceStatus.Ready);
        Assert.Equal(calls + 1, f.Calls);
    }

    [Fact]
    public void A_failed_self_test_turns_prices_off_for_the_game_and_the_host_can_retry()
    {
        var (host, d, f) = AtWhiteElephant(problem: NodeGiftPricer.ProblemNoLogin);
        var v = host.Session.GetWhiteElephantView()!;
        Assert.False(v.GiftPrices);
        Assert.Equal("selfTest", v.PriceOff);
        Assert.Contains(d.Of("event"), e => e.GetProperty("name").GetString() == "priceProblem");
        var we = host.Session.State.WhiteElephant!;
        host.Session.WeUnwrap(we.Current!.Value);
        Upload(host, "fake:a", "u1");
        StepUntil(host, () => we.Gifts.Count == 1);
        host.Step(1);
        Assert.Equal(0, f.Calls);
        Assert.Equal(PriceStatus.None, View(host).PriceStatus);

        host.OnDisplayMessage(d, JsonSerializer.Serialize(new { t = "host", cmd = "giftPriceRetry" }));
        host.Step(0);
        Assert.False(d.Reply("giftPriceRetry").GetProperty("ok").GetBoolean()); // still failing
        f.Problem = null;
        host.OnDisplayMessage(d, JsonSerializer.Serialize(new { t = "host", cmd = "giftPriceRetry" }));
        host.Step(0);
        Assert.True(d.Reply("giftPriceRetry").GetProperty("ok").GetBoolean());
        StepUntil(host, () => View(host).PriceStatus == PriceStatus.Ready);
        Assert.Null(host.Session.GetWhiteElephantView()!.PriceOff);
    }

    [Fact]
    public void Late_prices_land_after_the_exchange_and_after_a_new_game_in_the_history()
    {
        var (host, _, f) = AtWhiteElephant();
        f.Hold = new TaskCompletionSource();
        var gameId = host.Session.State.GameId;
        for (int k = 0; k < 2; k++)
        {
            var we = host.Session.State.WhiteElephant!;
            host.Session.WeUnwrap(we.Current!.Value);
            Upload(host, "fake:a", "u" + k, (byte)(80 + k * 60));
            StepUntil(host, () => host.Session.State.WhiteElephant!.Gifts.Count == k + 1);
        }
        host.Step(1);
        Assert.Equal(Phase.Finished, host.Session.Phase);
        var data = new DataStore(_dir);
        Assert.All(data.ReadHistory(gameId)!.Gifts, g => Assert.Null(g.Price));
        host.Session.NewGame();                     // the second lookup lands in the history file only
        host.Step(1);
        f.Hold.SetResult();
        StepUntil(host, () => data.ReadHistory(gameId)!.Gifts.All(g => g.Price is not null));
        Assert.All(data.ReadHistory(gameId)!.Gifts, g => Assert.Equal(3, g.Price!.Items.Count));
    }

    [Fact]
    public void A_retake_requeues_and_the_old_answer_is_dropped()
    {
        var (host, _, f) = AtWhiteElephant();
        f.Hold = new TaskCompletionSource();
        var we = host.Session.State.WhiteElephant!;
        host.Session.WeUnwrap(we.Current!.Value);
        Upload(host, "fake:a", "u1");
        StepUntil(host, () => we.Gifts.Count == 1 && f.Calls == 1);
        var gift = we.Gifts[0];
        Assert.True(host.Session.RequestRetake(gift.Id));
        Upload(host, "fake:b", "u2", 60);
        StepUntil(host, () => gift.PriceShot == 2 && f.Calls == 2);
        Assert.Equal(PriceStatus.Pending, gift.PriceStatus);
        f.Hold.SetResult();
        StepUntil(host, () => gift.PriceStatus == PriceStatus.Ready);
        Assert.Equal(2, f.Calls);
    }
}
