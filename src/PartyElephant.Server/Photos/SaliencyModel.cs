using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using SkiaSharp;
using SessionOptions = Microsoft.ML.OnnxRuntime.SessionOptions;

namespace PartyElephant.Server.Photos;

/// <summary>
/// Salient-object segmentation with IS-Net general-use (models/isnet-general-use.onnx, Apache-2.0; docs/MODELS.md).
/// ONNX Runtime with DirectML (GPU), falling back to CPU. Not thread-safe: use from one worker thread.
/// </summary>
public sealed class SaliencyModel : IDisposable
{
    public const string FileName = "isnet-general-use.onnx";
    public const int Size = 1024;

    private readonly InferenceSession _session;
    private readonly string _input;
    public string Provider { get; }

    private SaliencyModel(InferenceSession session, string provider)
    {
        _session = session;
        _input = session.InputMetadata.Keys.First();
        Provider = provider;
    }

    /// <summary>Loads the model (DirectML first, CPU if that fails). Throws when the file is missing or unusable.</summary>
    public static SaliencyModel Load(string path, bool allowGpu = true, ILogger? log = null)
    {
        if (!File.Exists(path)) throw new FileNotFoundException("saliency model missing", path);
        if (allowGpu)
        {
            try
            {
                var so = new SessionOptions
                {
                    GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL,
                    EnableMemoryPattern = false, ExecutionMode = ExecutionMode.ORT_SEQUENTIAL, // required by DirectML
                };
                so.AppendExecutionProvider_DML(0);
                var m = new SaliencyModel(new InferenceSession(path, so), "DirectML");
                m.Predict(new SKBitmap(64, 64)); // smoke test (DirectML failures often surface on the first run)
                return m;
            }
            catch (Exception ex) { log?.LogWarning(ex, "DirectML unavailable for the saliency model; using the CPU"); }
        }
        var cpu = new SessionOptions { GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL };
        return new SaliencyModel(new InferenceSession(path, cpu), "CPU");
    }

    /// <summary>Saliency mask Size×Size, values 0..1 (min–max normalized, as IS-Net expects).</summary>
    public float[] Predict(SKBitmap image)
    {
        using var small = new SKBitmap(new SKImageInfo(Size, Size, SKColorType.Rgba8888, SKAlphaType.Unpremul));
        using (var c = new SKCanvas(small))
        using (var img = SKImage.FromBitmap(image))
            c.DrawImage(img, new SKRect(0, 0, Size, Size), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        var input = new DenseTensor<float>([1, 3, Size, Size]);
        var buf = input.Buffer.Span;
        var px = small.GetPixelSpan();
        int plane = Size * Size;
        for (int i = 0; i < plane; i++)
        {
            // IS-Net: x/255 − 0.5 (std 1)
            buf[i] = px[i * 4] / 255f - 0.5f;
            buf[plane + i] = px[i * 4 + 1] / 255f - 0.5f;
            buf[2 * plane + i] = px[i * 4 + 2] / 255f - 0.5f;
        }
        using var results = _session.Run([NamedOnnxValue.CreateFromTensor(_input, input)]);
        var outT = results.First().AsTensor<float>();
        var mask = new float[plane];
        int k = 0;
        foreach (var v in outT) { if (k >= plane) break; mask[k++] = v; }
        float mn = float.MaxValue, mx = float.MinValue;
        foreach (var v in mask) { if (v < mn) mn = v; if (v > mx) mx = v; }
        float range = mx - mn;
        // Nothing salient anywhere (raw peak low or flat): an empty mask, so no crop.
        if (range < 1e-6f || mx < 0.3f) { Array.Clear(mask); return mask; }
        for (int i = 0; i < plane; i++) mask[i] = (mask[i] - mn) / range;
        return mask;
    }

    public void Dispose() => _session.Dispose();
}
