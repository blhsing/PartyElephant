using PartyElephant.Core;

namespace PartyElephant.Server.Photos;

/// <summary>
/// Saliency mask → crop rectangle (PLAN §5 "Auto-crop"): largest confident component, ~7 % margin, grown toward a
/// pleasant aspect ratio, clamped to the image; no crop when there is no clear object or it fills most of the photo.
/// </summary>
public static class CropMath
{
    public const float Threshold = 0.5f;
    /// <summary>Mean mask value inside the component must reach this to count as a clear object.</summary>
    public const float MinConfidence = 0.75f;
    /// <summary>Component smaller than this fraction of the image: no clear object.</summary>
    public const double MinAreaFraction = 0.01;
    /// <summary>Object (or final crop) covering more than this fraction of the image: keep the original.</summary>
    public const double MaxCoverFraction = 0.85;
    public const double Margin = 0.07;
    public static readonly double[] Ratios = [1.0, 4.0 / 3, 3.0 / 4, 3.0 / 2, 2.0 / 3, 16.0 / 9, 9.0 / 16];

    /// <summary>
    /// <paramref name="mask"/> is maskW×maskH, values 0..1, covering the whole image of imageW×imageH.
    /// Returns null when the photo should stay uncropped.
    /// </summary>
    public static CropRect? Compute(float[] mask, int maskW, int maskH, int imageW, int imageH)
    {
        if (mask.Length != maskW * maskH || imageW <= 0 || imageH <= 0) return null;
        var bbox = LargestComponent(mask, maskW, maskH);
        if (bbox is null) return null;
        var (bx0, by0, bx1, by1, area, conf) = bbox.Value;
        double total = (double)maskW * maskH;
        if (area < MinAreaFraction * total || conf < MinConfidence) return null;

        // Mask → image coordinates (bbox edges inclusive → exclusive).
        double sx = (double)imageW / maskW, sy = (double)imageH / maskH;
        double x0 = bx0 * sx, y0 = by0 * sy, x1 = (bx1 + 1) * sx, y1 = (by1 + 1) * sy;
        if ((x1 - x0) * (y1 - y0) > MaxCoverFraction * imageW * imageH) return null;

        // Margin around the object.
        double m = Margin * Math.Max(x1 - x0, y1 - y0);
        x0 -= m; y0 -= m; x1 += m; y1 += m;

        // Grow the shorter side toward the nearest pleasant ratio (never shrink the object box).
        double w = x1 - x0, h = y1 - y0, aspect = w / h;
        double target = Ratios.OrderBy(r => Math.Abs(Math.Log(r / aspect))).First();
        if (target > aspect) { double nw = h * target; x0 -= (nw - w) / 2; x1 += (nw - w) / 2; }
        else { double nh = w / target; y0 -= (nh - h) / 2; y1 += (nh - h) / 2; }

        // Keep inside the image: shift first, then clip.
        (x0, x1) = Fit(x0, x1, imageW);
        (y0, y1) = Fit(y0, y1, imageH);
        int X = (int)Math.Floor(x0), Y = (int)Math.Floor(y0);
        int W = Math.Min(imageW - X, (int)Math.Ceiling(x1) - X), H = Math.Min(imageH - Y, (int)Math.Ceiling(y1) - Y);
        if (W <= 0 || H <= 0) return null;
        if ((double)W * H > MaxCoverFraction * imageW * imageH) return null; // barely smaller than the photo
        return new CropRect(X, Y, W, H, imageW, imageH);
    }

    private static (double, double) Fit(double a, double b, int size)
    {
        double len = b - a;
        if (len >= size) return (0, size);
        if (a < 0) { b -= a; a = 0; }
        if (b > size) { a -= b - size; b = size; }
        return (Math.Max(0, a), Math.Min(size, b));
    }

    /// <summary>Bounding box, area and mean confidence of the largest 4-connected component above the threshold.</summary>
    public static (int X0, int Y0, int X1, int Y1, int Area, float Confidence)? LargestComponent(float[] mask, int w, int h)
    {
        var label = new int[mask.Length];
        var stack = new Stack<int>();
        (int, int, int, int, int, float)? best = null;
        int next = 0;
        for (int start = 0; start < mask.Length; start++)
        {
            if (label[start] != 0 || mask[start] < Threshold) continue;
            next++;
            int x0 = int.MaxValue, y0 = int.MaxValue, x1 = -1, y1 = -1, area = 0;
            double sum = 0;
            label[start] = next;
            stack.Push(start);
            while (stack.Count > 0)
            {
                int i = stack.Pop();
                int x = i % w, y = i / w;
                area++; sum += mask[i];
                if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y;
                void Visit(int j) { if (label[j] == 0 && mask[j] >= Threshold) { label[j] = next; stack.Push(j); } }
                if (x > 0) Visit(i - 1);
                if (x < w - 1) Visit(i + 1);
                if (y > 0) Visit(i - w);
                if (y < h - 1) Visit(i + w);
            }
            if (best is null || area > best.Value.Item5) best = (x0, y0, x1, y1, area, (float)(sum / area));
        }
        return best;
    }
}
