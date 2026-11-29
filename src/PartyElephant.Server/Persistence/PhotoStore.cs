using SkiaSharp;

namespace PartyElephant.Server.Persistence;

/// <summary>A decoded, normalized gift photo ready to be written: full (≤1600 px) and thumbnail (≤320 px) JPEGs.</summary>
public sealed record PreparedPhoto(byte[] Full, byte[] Thumb, int Width, int Height);

/// <summary>
/// Gift photos under photos\: {giftId}.jpg (full) and {giftId}.thumb.jpg. Image work uses SkiaSharp (MIT).
/// EXIF orientation is applied so photos display upright everywhere.
/// </summary>
public sealed class PhotoStore(DataStore data)
{
    public const int FullMax = 1600;
    public const int ThumbMax = 320;
    public const int MaxUploadBytes = 12 * 1024 * 1024;

    public string FullPath(string giftId) => Path.Combine(data.PhotosDir, giftId + ".jpg");
    public string ThumbPath(string giftId) => Path.Combine(data.PhotosDir, giftId + ".thumb.jpg");

    /// <summary>Decode and resize an uploaded image (JPEG/PNG/WebP/HEIF where Skia supports it). Null if not an image.</summary>
    public static PreparedPhoto? Prepare(byte[] input)
    {
        if (input.Length == 0 || input.Length > MaxUploadBytes) return null;
        using var codec = SKCodec.Create(new MemoryStream(input));
        if (codec is null) return null;
        using var raw = SKBitmap.Decode(codec);
        if (raw is null) return null;
        using var upright = ApplyOrigin(raw, codec.EncodedOrigin);
        var full = Encode(upright, FullMax, 85);
        var thumb = Encode(upright, ThumbMax, 78);
        return new PreparedPhoto(full, thumb, upright.Width, upright.Height);
    }

    public void Write(string giftId, PreparedPhoto photo)
    {
        data.WriteAtomic(FullPath(giftId), photo.Full);
        data.WriteAtomic(ThumbPath(giftId), photo.Thumb);
    }

    /// <summary>Bytes of the photo; thumb falls back to full. Null when missing or the id is unsafe.</summary>
    public byte[]? Read(string giftId, bool thumb)
    {
        if (!DataStore.IsSafeId(giftId)) return null;
        var p = thumb ? ThumbPath(giftId) : FullPath(giftId);
        if (!File.Exists(p)) p = FullPath(giftId);
        return File.Exists(p) ? File.ReadAllBytes(p) : null;
    }

    private static byte[] Encode(SKBitmap src, int max, int quality)
    {
        double scale = Math.Min(1.0, (double)max / Math.Max(src.Width, src.Height));
        int w = Math.Max(1, (int)Math.Round(src.Width * scale)), h = Math.Max(1, (int)Math.Round(src.Height * scale));
        using var img = scale < 1.0 ? src.Resize(new SKImageInfo(w, h), new SKSamplingOptions(SKCubicResampler.Mitchell)) : src.Copy();
        using var image = SKImage.FromBitmap(img);
        using var enc = image.Encode(SKEncodedImageFormat.Jpeg, quality);
        return enc.ToArray();
    }

    private static SKBitmap ApplyOrigin(SKBitmap src, SKEncodedOrigin origin)
    {
        if (origin is SKEncodedOrigin.TopLeft or SKEncodedOrigin.Default) return src.Copy();
        bool swap = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
        int w = swap ? src.Height : src.Width, h = swap ? src.Width : src.Height;
        var dst = new SKBitmap(w, h, src.ColorType, src.AlphaType);
        using var c = new SKCanvas(dst);
        switch (origin)
        {
            case SKEncodedOrigin.TopRight: c.Scale(-1, 1, w / 2f, 0); break;
            case SKEncodedOrigin.BottomRight: c.RotateDegrees(180, w / 2f, h / 2f); break;
            case SKEncodedOrigin.BottomLeft: c.Scale(1, -1, 0, h / 2f); break;
            case SKEncodedOrigin.LeftTop: c.RotateDegrees(90); c.Scale(1, -1); break;          // transpose
            case SKEncodedOrigin.RightTop: c.Translate(w, 0); c.RotateDegrees(90); break;      // 90° clockwise
            case SKEncodedOrigin.RightBottom: c.Translate(w, h); c.RotateDegrees(90); c.Scale(-1, 1); break; // transverse
            case SKEncodedOrigin.LeftBottom: c.Translate(0, h); c.RotateDegrees(270); break;
        }
        c.DrawBitmap(src, 0, 0);
        return dst;
    }
}
