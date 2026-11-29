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
using Xunit.Abstractions;

namespace PartyElephant.Tests;

public class ServerCropMathTests
{
    private static float[] Mask(int w, int h, params (int X0, int Y0, int X1, int Y1, float V)[] boxes)
    {
        var m = new float[w * h];
        foreach (var b in boxes)
            for (int y = b.Y0; y < b.Y1; y++) for (int x = b.X0; x < b.X1; x++) m[y * w + x] = b.V;
        return m;
    }

    [Fact]
    public void Object_in_the_middle_gets_margin_and_a_pleasant_ratio()
    {
        var m = Mask(100, 100, (40, 30, 60, 70, 1f)); // 20×40 box on a 1000×1000 image → 200×400
        var c = CropMath.Compute(m, 100, 100, 1000, 1000)!;
        Assert.True(c.X <= 400 && c.Y <= 300 && c.X + c.Width >= 600 && c.Y + c.Height >= 700); // contains the object
        Assert.InRange(300 - c.Y, 27, 29);  // ~7 % of the 400 px side as margin
        double ratio = (double)c.Width / c.Height;
        Assert.Contains(CropMath.Ratios, r => Math.Abs(r - ratio) < 0.02);
    }

    [Fact]
    public void Crop_is_clamped_inside_the_image()
    {
        var m = Mask(100, 100, (0, 0, 30, 30, 1f));
        var c = CropMath.Compute(m, 100, 100, 1600, 1200)!;
        Assert.Equal(0, c.X);
        Assert.Equal(0, c.Y);
        Assert.True(c.X + c.Width <= 1600 && c.Y + c.Height <= 1200);
        Assert.Equal(1600, c.ImageWidth);
    }

    [Fact]
    public void No_clear_object_or_almost_everything_means_no_crop()
    {
        Assert.Null(CropMath.Compute(new float[100 * 100], 100, 100, 800, 600));                   // empty
        Assert.Null(CropMath.Compute(Mask(100, 100, (5, 5, 96, 96, 1f)), 100, 100, 800, 600));      // > 85 %
        Assert.Null(CropMath.Compute(Mask(100, 100, (50, 50, 55, 55, 1f)), 100, 100, 800, 600));    // tiny speck
        Assert.Null(CropMath.Compute(Mask(100, 100, (30, 30, 70, 70, 0.55f)), 100, 100, 800, 600)); // unsure
        Assert.Null(CropMath.Compute(Mask(100, 100, (2, 2, 98, 92, 1f)), 100, 100, 800, 600));      // crop ≈ photo
    }

    [Fact]
    public void Largest_component_wins()
    {
        var m = Mask(100, 100, (5, 5, 15, 15, 1f), (50, 40, 80, 80, 0.9f));
        var c = CropMath.Compute(m, 100, 100, 100, 100)!;
        Assert.True(c.X > 15 && c.X <= 50);
    }
}

public sealed class ServerAutoCropTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "pe_server_tests", Guid.NewGuid().ToString("N"));
    private readonly ITestOutputHelper _out;
    public ServerAutoCropTests(ITestOutputHelper output) => _out = output;
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    /// <summary>Synchronous fake: crops every photo to a fixed rectangle (or reports a problem).</summary>
    private sealed class FakeCropper(PhotoStore photos, string? problem = null) : IGiftCropper
    {
        public event Action<CropJobResult>? Completed;
        public void Enqueue(string giftId, int photoVersion)
        {
            if (problem is not null) { Completed?.Invoke(new CropJobResult(giftId, photoVersion, null, problem, 0)); return; }
            using var img = SKBitmap.Decode(photos.ReadOriginal(giftId)!);
            var crop = new CropRect(100, 50, 300, 300, img.Width, img.Height);
            photos.WriteCrop(giftId, img, crop);
            Completed?.Invoke(new CropJobResult(giftId, photoVersion, crop, null, 1));
        }
    }

    private static byte[] Jpeg(int w, int h, Action<SKCanvas>? draw = null)
    {
        using var bmp = new SKBitmap(w, h);
        using (var c = new SKCanvas(bmp)) { c.Clear(new SKColor(235, 230, 220)); draw?.Invoke(c); }
        using var img = SKImage.FromBitmap(bmp);
        return img.Encode(SKEncodedImageFormat.Jpeg, 90).ToArray();
    }

    private (GameHost host, ServerFakeDisplay d, ServerFakeTransport t, PhotoStore photos) AtWhiteElephant(string? problem = null, IGiftCropper? cropper = null)
    {
        var data = new DataStore(_dir);
        data.SaveSettings(CoreKit.Settings(1));
        var photos = new PhotoStore(data);
        var t = new ServerFakeTransport();
        var host = new GameHost(new ServerOptions { DataDir = _dir, NoNetwork = true, Fresh = true }, data, photos,
            NullLogger.Instance, () => [t], new NullNetworkControl(), CoreKit.Options(durationTicks: 20));
        host.Cropper = cropper ?? new FakeCropper(photos, problem);
        var d = new ServerFakeDisplay();
        host.AddDisplay(d);
        foreach (var n in new[] { "a", "b" })
        {
            host.OnConnected("fake:" + n, new PhoneLinkInfo("relay", null, null));
            host.OnMessage("fake:" + n, JsonSerializer.SerializeToElement(new { t = "hello", playerKey = n, name = n, avatarId = n, lang = "en" }));
        }
        host.Step(0);
        host.Session.Start(); host.Session.ForceStart();
        for (int i = 0; i < 2000 && host.Session.Phase != Phase.RoundResults; i++) host.Step(1);
        host.Session.Next(); host.Session.Next();
        host.Step(0);
        return (host, d, t, photos);
    }

    private static void Upload(GameHost host, string conn, byte[] jpeg, string upId)
    {
        host.OnMessage(conn, JsonSerializer.SerializeToElement(new { t = "photo", upId, seq = 0, last = true, data = Convert.ToBase64String(jpeg) }));
    }

    private static void StepUntil(GameHost host, Func<bool> cond)
    {
        var sw = Stopwatch.StartNew();
        while (!cond()) { Assert.True(sw.ElapsedMilliseconds < 10_000, "timed out"); host.Step(1); Thread.Sleep(1); }
    }

    [Fact]
    public void Auto_crop_is_applied_toggled_by_the_host_recorded_and_redone_on_retake()
    {
        var (host, d, _, photos) = AtWhiteElephant();
        int cur = host.Session.State.WhiteElephant!.Current!.Value;
        Assert.True(host.Session.WeUnwrap(cur));
        Upload(host, "fake:a", Jpeg(800, 600), "u1");
        StepUntil(host, () => host.Session.State.WhiteElephant.Gifts.Count == 1 && host.Session.State.WhiteElephant.Gifts[0].Cropped);
        var gift = host.Session.State.WhiteElephant.Gifts[0];
        Assert.Equal(new CropRect(100, 50, 300, 300, 800, 600), gift.Crop);
        Assert.True(host.GiftUsesCrop(gift.Id));
        Assert.Contains(d.Of("event"), e => e.GetProperty("name").GetString() == "giftCropped");
        var view = host.Session.GetWhiteElephantView()!.Gifts[0];
        Assert.True(view.Cropped);
        using (var b = SKBitmap.Decode(photos.Read(gift.Id, thumb: false, cropped: true))) Assert.Equal(300, b.Width);
        using (var b = SKBitmap.Decode(photos.Read(gift.Id, thumb: false, cropped: false))) Assert.Equal(800, b.Width);

        // Host reverts, then re-applies.
        host.OnDisplayMessage(d, JsonSerializer.Serialize(new { t = "host", cmd = "giftCrop", giftId = gift.Id, use = false }));
        host.Step(0);
        Assert.True(d.Reply("giftCrop").GetProperty("ok").GetBoolean());
        Assert.False(gift.Cropped);
        Assert.False(host.GiftUsesCrop(gift.Id));
        Assert.Contains(host.Session.State.WhiteElephant.Log, l => l.Act == "cropOff");
        host.OnDisplayMessage(d, JsonSerializer.Serialize(new { t = "host", cmd = "giftCrop", giftId = gift.Id, use = true }));
        host.Step(0);
        Assert.True(gift.Cropped);
        Assert.True(host.Session.BuildHistory().Gifts.Single().Cropped);
        Assert.NotNull(host.Session.BuildHistory().Gifts.Single().Crop);

        // Retake: new photo, crop computed again (on by default).
        Assert.True(host.Session.RequestRetake(gift.Id));
        Upload(host, "fake:b", Jpeg(640, 480), "u2");
        StepUntil(host, () => gift.Crop?.ImageWidth == 640);
        Assert.True(gift.Cropped);
    }

    [Fact]
    public void Missing_model_leaves_photos_uncropped_and_tells_the_tv_once()
    {
        var (host, d, _, _) = AtWhiteElephant(problem: GiftCropper.ProblemNoModel);
        int cur = host.Session.State.WhiteElephant!.Current!.Value;
        host.Session.WeUnwrap(cur);
        Upload(host, "fake:a", Jpeg(800, 600), "u1");
        StepUntil(host, () => host.Session.State.WhiteElephant.Gifts.Count == 1);
        host.Step(2);
        var gift = host.Session.State.WhiteElephant.Gifts[0];
        Assert.False(gift.Cropped);
        Assert.Null(gift.Crop);
        host.OnDisplayMessage(d, JsonSerializer.Serialize(new { t = "host", cmd = "giftCrop", giftId = gift.Id, use = true }));
        host.Step(0);
        Assert.False(d.Reply("giftCrop").GetProperty("ok").GetBoolean());
        int next = host.Session.State.WhiteElephant.Current!.Value;
        host.Session.WeUnwrap(next);
        Upload(host, "fake:b", Jpeg(800, 600), "u2");
        StepUntil(host, () => host.Session.State.WhiteElephant.Gifts.Count == 2);
        host.Step(2);
        Assert.Single(d.Of("event"), e => e.GetProperty("name").GetString() == "photoProblem");
    }

    /// <summary>Holds jobs until Release (a crop still running when the game ends).</summary>
    private sealed class DelayedCropper(PhotoStore photos) : IGiftCropper
    {
        private readonly List<(string, int)> _jobs = [];
        public event Action<CropJobResult>? Completed;
        public void Enqueue(string giftId, int photoVersion) { lock (_jobs) _jobs.Add((giftId, photoVersion)); }
        public void Release()
        {
            List<(string, int)> jobs;
            lock (_jobs) { jobs = [.. _jobs]; _jobs.Clear(); }
            foreach (var (id, v) in jobs)
            {
                using var img = SKBitmap.Decode(photos.ReadOriginal(id)!);
                var crop = new CropRect(10, 10, 200, 200, img.Width, img.Height);
                photos.WriteCrop(id, img, crop);
                Completed?.Invoke(new CropJobResult(id, v, crop, null, 1));
            }
        }
    }

    private void PlayExchange(GameHost host)
    {
        for (int k = 0; k < 2; k++)
        {
            int cur = host.Session.State.WhiteElephant!.Current!.Value;
            Assert.True(host.Session.WeUnwrap(cur));
            Upload(host, "fake:a", Jpeg(800, 600), "u" + k);
            StepUntil(host, () => host.Session.State.WhiteElephant.Gifts.Count == k + 1);
        }
        host.Step(1);
        Assert.Equal(Phase.Finished, host.Session.Phase);
    }

    [Fact]
    public void Late_crops_update_the_written_history_even_after_a_new_game()
    {
        var cropper = new DelayedCropper(new PhotoStore(new DataStore(_dir)));
        var (host, _, _, _) = AtWhiteElephant(cropper: cropper);
        var gameId = host.Session.State.GameId;
        PlayExchange(host);
        var data = new DataStore(_dir);
        Assert.All(data.ReadHistory(gameId)!.Gifts, g => Assert.False(g.Cropped));

        cropper.Release();                       // crops finish after the game ended
        host.Step(1);
        Assert.All(data.ReadHistory(gameId)!.Gifts, g => Assert.True(g.Cropped && g.Crop is not null));

    }

    [Fact]
    public void Crop_finishing_after_newGame_goes_into_that_games_history()
    {
        var cropper = new DelayedCropper(new PhotoStore(new DataStore(_dir)));
        var (host, _, _, _) = AtWhiteElephant(cropper: cropper);
        var gameId = host.Session.State.GameId;
        PlayExchange(host);
        host.Session.NewGame();
        host.Step(1);
        cropper.Release();
        host.Step(1);
        Assert.All(new DataStore(_dir).ReadHistory(gameId)!.Gifts, g => Assert.True(g.Cropped));
    }

    [Fact]
    public void Host_toggles_the_crop_of_a_gift_in_history()
    {
        var (host, d, _, _) = AtWhiteElephant();
        var gameId = host.Session.State.GameId;
        PlayExchange(host);
        var data = new DataStore(_dir);
        var giftId = data.ReadHistory(gameId)!.Gifts[0].GiftId;
        // Finished game still in the session: changes live and rewrites the history file.
        host.OnDisplayMessage(d, JsonSerializer.Serialize(new { t = "host", cmd = "giftCrop", giftId, use = false }));
        host.Step(0);
        Assert.True(d.Reply("giftCrop").GetProperty("ok").GetBoolean());
        Assert.False(data.ReadHistory(gameId)!.Gifts.Single(g => g.GiftId == giftId).Cropped);
        // After a new game: only the history file (gameId optional; derived from the gift id).
        host.Session.NewGame();
        host.Step(0);
        host.OnDisplayMessage(d, JsonSerializer.Serialize(new { t = "host", cmd = "giftCrop", giftId, use = true, gameId }));
        host.Step(0);
        Assert.True(d.Reply("giftCrop").GetProperty("ok").GetBoolean());
        Assert.True(data.ReadHistory(gameId)!.Gifts.Single(g => g.GiftId == giftId).Cropped);
        host.OnDisplayMessage(d, JsonSerializer.Serialize(new { t = "host", cmd = "giftCrop", giftId, use = false }));
        host.Step(0);
        Assert.False(data.ReadHistory(gameId)!.Gifts.Single(g => g.GiftId == giftId).Cropped);
        Assert.Contains(d.Of("event"), e => e.GetProperty("name").GetString() == "historyChanged");
    }

    [Fact]
    public void Real_model_crops_a_gift_on_a_plain_background()
    {
        var path = new ServerOptions().ResolveModel(SaliencyModel.FileName);
        if (path is null) { _out.WriteLine("SKIPPED: models/isnet-general-use.onnx not present (run tools/fetch-models.ps1)"); return; }
        foreach (bool gpu in new[] { true, false })
        {
            using var model = SaliencyModel.Load(path, allowGpu: gpu);
            using var gift = SKBitmap.Decode(Jpeg(1600, 1200, c =>
            {
                using var p = new SKPaint { Color = SKColors.Crimson, IsAntialias = true };
                c.DrawRoundRect(new SKRect(560, 380, 1060, 820), 30, 30, p);
                p.Color = SKColors.Gold;
                c.DrawRect(785, 380, 50, 440, p);
                c.DrawRect(560, 575, 500, 50, p);
            }));
            model.Predict(gift); // warm-up
            var sw = Stopwatch.StartNew();
            const int runs = 3;
            CropRect? crop = null;
            for (int i = 0; i < runs; i++) crop = CropMath.Compute(model.Predict(gift), SaliencyModel.Size, SaliencyModel.Size, 1600, 1200);
            _out.WriteLine($"{model.Provider}: {sw.Elapsed.TotalMilliseconds / runs:F0} ms per 1600x1200 photo (mask + crop)");
            Assert.NotNull(crop);
            Assert.True(crop!.X <= 560 && crop.Y <= 380 && crop.X + crop.Width >= 1060 && crop.Y + crop.Height >= 820, crop.ToString());
            Assert.True(crop.Width * crop.Height < 0.6 * 1600 * 1200, crop.ToString());

            // Plain photo with nothing in it: stays uncropped.
            using var empty = SKBitmap.Decode(Jpeg(1600, 1200));
            Assert.Null(CropMath.Compute(model.Predict(empty), SaliencyModel.Size, SaliencyModel.Size, 1600, 1200));
        }
    }
}
