using System.Diagnostics;
using System.Threading.Channels;
using PartyElephant.Core;
using PartyElephant.Server.Persistence;
using SkiaSharp;

namespace PartyElephant.Server.Photos;

/// <summary>Result of an auto-crop job (Crop null = keep the original).</summary>
public sealed record CropJobResult(string GiftId, int PhotoVersion, CropRect? Crop, string? Problem, double Milliseconds);

/// <summary>Auto-crops gift photos off the game loop.</summary>
public interface IGiftCropper
{
    /// <summary>Queue a crop of the stored full photo of <paramref name="giftId"/>. Never blocks.</summary>
    void Enqueue(string giftId, int photoVersion);
    /// <summary>Raised on the worker thread when a job finishes (post it to the game loop).</summary>
    event Action<CropJobResult>? Completed;
}

/// <summary>
/// One background worker thread with a queue: loads the saliency model once (DirectML, CPU fallback), computes the
/// crop, writes photos\{giftId}.crop.jpg / .crop.thumb.jpg, and reports back. If the model is missing or fails,
/// jobs complete with a problem key and photos stay uncropped.
/// </summary>
public sealed class GiftCropper : IGiftCropper, IDisposable
{
    public const string ProblemNoModel = "photo.crop.noModel";
    public const string ProblemFailed = "photo.crop.failed";

    private readonly PhotoStore _photos;
    private readonly string? _modelPath;
    private readonly ILogger _log;
    private readonly Channel<(string GiftId, int Version)> _jobs = Channel.CreateUnbounded<(string, int)>(new() { SingleReader = true });
    private readonly Thread _worker;
    private SaliencyModel? _model;
    private string? _loadProblem;
    private bool _loaded;

    public event Action<CropJobResult>? Completed;
    public string? Provider => _model?.Provider;

    public GiftCropper(PhotoStore photos, string? modelPath, ILogger log, bool warmUp = true)
    {
        _photos = photos;
        _modelPath = modelPath;
        _log = log;
        _worker = new Thread(Run) { IsBackground = true, Name = "gift-cropper", Priority = ThreadPriority.BelowNormal };
        _worker.Start(warmUp);
    }

    public void Enqueue(string giftId, int photoVersion) => _jobs.Writer.TryWrite((giftId, photoVersion));

    private void EnsureModel()
    {
        if (_loaded) return;
        _loaded = true;
        if (_modelPath is null || !File.Exists(_modelPath)) { _loadProblem = ProblemNoModel; _log.LogWarning("Auto-crop off: model not found ({Path})", _modelPath ?? "models/" + SaliencyModel.FileName); return; }
        try
        {
            var sw = Stopwatch.StartNew();
            _model = SaliencyModel.Load(_modelPath, allowGpu: true, _log);
            _log.LogInformation("Auto-crop model loaded on {Provider} in {Ms} ms", _model.Provider, sw.ElapsedMilliseconds);
        }
        catch (Exception ex) { _loadProblem = ProblemFailed; _log.LogError(ex, "Auto-crop model failed to load"); }
    }

    private void Run(object? warmUp)
    {
        if (warmUp is true) EnsureModel(); // load + warm up at startup so the first gift is quick
        var reader = _jobs.Reader;
        while (reader.WaitToReadAsync().AsTask().GetAwaiter().GetResult())
        {
            while (reader.TryRead(out var job))
            {
                var sw = Stopwatch.StartNew();
                CropJobResult result;
                try
                {
                    EnsureModel();
                    result = _model is null
                        ? new CropJobResult(job.GiftId, job.Version, null, _loadProblem, 0)
                        : Process(job.GiftId, job.Version, sw);
                }
                catch (Exception ex)
                {
                    _log.LogError(ex, "auto-crop of {Gift} failed", job.GiftId);
                    result = new CropJobResult(job.GiftId, job.Version, null, ProblemFailed, sw.Elapsed.TotalMilliseconds);
                }
                try { Completed?.Invoke(result); } catch (Exception ex) { _log.LogError(ex, "auto-crop callback failed"); }
            }
        }
    }

    private CropJobResult Process(string giftId, int version, Stopwatch sw)
    {
        var bytes = _photos.ReadOriginal(giftId);
        if (bytes is null) return new CropJobResult(giftId, version, null, null, 0);
        using var image = SKBitmap.Decode(bytes);
        if (image is null) return new CropJobResult(giftId, version, null, null, 0);
        var mask = _model!.Predict(image);
        var crop = CropMath.Compute(mask, SaliencyModel.Size, SaliencyModel.Size, image.Width, image.Height);
        if (crop is not null) _photos.WriteCrop(giftId, image, crop);
        _log.LogInformation("auto-crop {Gift}: {Crop} in {Ms:F0} ms ({Provider})", giftId, crop?.ToString() ?? "none",
            sw.Elapsed.TotalMilliseconds, _model.Provider);
        return new CropJobResult(giftId, version, crop, null, sw.Elapsed.TotalMilliseconds);
    }

    public void Dispose()
    {
        _jobs.Writer.TryComplete();
        _worker.Join(TimeSpan.FromSeconds(2));
        _model?.Dispose();
    }
}
