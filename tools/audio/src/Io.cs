// File IO: PCM WAV read/write (16-bit out, 16/24/32-bit and float in, optional 'smpl' loop chunk),
// OGG Vorbis encode (OggVorbisEncoder) and decode (NVorbis), and an ffmpeg runner for other formats.
using System.Diagnostics;
using OggVorbisEncoder;

namespace PeAudio;

public static class Io
{
    public static string Ffmpeg = @"C:\Program Files\CapCut\Apps\3.7.0.1379\ffmpeg.exe";

    /// <summary>Writes 16-bit PCM WAV with TPDF dither (deterministic). r == null writes mono. loop adds a 'smpl' chunk looping the whole file.</summary>
    public static void WriteWav(string path, float[] l, float[] r, bool loop = false, int sr = A.SR)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        int ch = r == null ? 1 : 2, n = l.Length; var rng = new Rng(Rng.Hash(Path.GetFileName(path)));
        int dataBytes = n * ch * 2, smplBytes = loop ? 8 + 36 + 24 : 0;
        using var fs = new FileStream(path, FileMode.Create, FileAccess.Write);
        using var w = new BinaryWriter(fs);
        w.Write("RIFF"u8); w.Write(4 + 24 + 8 + dataBytes + smplBytes); w.Write("WAVE"u8);
        w.Write("fmt "u8); w.Write(16); w.Write((short)1); w.Write((short)ch); w.Write(sr); w.Write(sr * ch * 2); w.Write((short)(ch * 2)); w.Write((short)16);
        w.Write("data"u8); w.Write(dataBytes);
        var bytes = new byte[dataBytes]; int p = 0;
        for (int i = 0; i < n; i++)
            for (int c = 0; c < ch; c++)
            {
                double v = (c == 0 ? l[i] : r[i]) * 32767.0 + (rng.U() - rng.U());
                int q = (int)Math.Round(v); if (q > 32767) q = 32767; if (q < -32768) q = -32768;
                bytes[p++] = (byte)q; bytes[p++] = (byte)(q >> 8);
            }
        w.Write(bytes);
        if (loop)
        {
            w.Write("smpl"u8); w.Write(36 + 24);
            w.Write(0); w.Write(0); w.Write(1000000000 / sr); w.Write(60); w.Write(0); w.Write(0); w.Write(0); w.Write(1); w.Write(0);
            w.Write(0); w.Write(0); w.Write(0); w.Write(n - 1); w.Write(0); w.Write(0);
        }
    }
    public static void WriteWav(string path, St s, bool loop = false) => WriteWav(path, s.L, s.R, loop);

    /// <summary>Reads PCM 16/24/32-bit or 32-bit float WAV; returns stereo (mono is duplicated) and the sample rate.</summary>
    public static (St s, int sr, int channels) ReadWav(string path)
    {
        var b = File.ReadAllBytes(path); int pos = 12; int ch = 1, bits = 16, sr = A.SR, fmt = 1; float[] l = null, r = null;
        while (pos + 8 <= b.Length)
        {
            string id = System.Text.Encoding.ASCII.GetString(b, pos, 4); long sz = BitConverter.ToUInt32(b, pos + 4); int body = pos + 8;
            if (id == "fmt ") { fmt = BitConverter.ToUInt16(b, body); ch = BitConverter.ToInt16(b, body + 2); sr = BitConverter.ToInt32(b, body + 4); bits = BitConverter.ToInt16(b, body + 14); if (fmt == 0xFFFE && sz >= 26) fmt = BitConverter.ToUInt16(b, body + 24); }
            else if (id == "data")
            {
                if (sz > b.Length - body) sz = b.Length - body;   // streamed WAV (ffmpeg pipe) may carry a bogus size
                int bps = bits / 8, n = (int)(sz / (ch * bps)); l = new float[n]; r = new float[n];
                for (int i = 0; i < n; i++)
                    for (int c = 0; c < Math.Min(ch, 2); c++)
                    {
                        int o = body + (i * ch + c) * bps; float v;
                        if (fmt == 3) v = bps == 8 ? (float)BitConverter.ToDouble(b, o) : BitConverter.ToSingle(b, o);
                        else if (bps == 2) v = BitConverter.ToInt16(b, o) / 32768f;
                        else if (bps == 3) v = ((b[o] | (b[o + 1] << 8) | ((sbyte)b[o + 2] << 16))) / 8388608f;
                        else v = BitConverter.ToInt32(b, o) / 2147483648f;
                        if (c == 0) l[i] = v; else r[i] = v;
                    }
                if (ch == 1) Array.Copy(l, r, n);
                break;
            }
            pos = (int)(body + sz + (sz & 1));
        }
        if (l == null) throw new InvalidDataException($"{path}: no data chunk");
        return (new St(l, r), sr, ch);
    }

    /// <summary>Decodes any file ffmpeg understands to 48 kHz stereo float.</summary>
    public static St Decode(string path)
    {
        string ext = Path.GetExtension(path).ToLowerInvariant();
        if (ext == ".ogg") { var (s, sr) = ReadOgg(path); return sr == A.SR ? s : D.Resample(s, (double)A.SR / sr); }
        if (ext == ".wav") { var (s, sr, _) = ReadWav(path); return sr == A.SR ? s : D.Resample(s, (double)A.SR / sr); }
        string tmp = Path.Combine(Path.GetTempPath(), "pe_audio_" + Guid.NewGuid().ToString("N") + ".wav");
        try
        {
            RunFfmpeg($"-v error -y -i \"{path}\" -ar {A.SR} -c:a pcm_f32le \"{tmp}\"");
            return ReadWav(tmp).s;
        }
        finally { try { File.Delete(tmp); } catch { } }
    }

    public static void RunFfmpeg(string args)
    {
        if (!File.Exists(Ffmpeg)) throw new FileNotFoundException("ffmpeg not found (pass --ffmpeg <path>)", Ffmpeg);
        var psi = new ProcessStartInfo(Ffmpeg, args) { RedirectStandardError = true, RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true };
        using var p = Process.Start(psi)!; string err = p.StandardError.ReadToEnd(); p.StandardOutput.ReadToEnd(); p.WaitForExit();
        if (p.ExitCode != 0) throw new InvalidOperationException($"ffmpeg failed ({p.ExitCode}): {err.Trim()}");
    }

    /// <summary>Encodes stereo float to OGG Vorbis VBR so that the stream decodes to EXACTLY s.Len samples (needed for seamless loops).
    /// The managed encoder ends its stream short of the input, so the input is padded (for loops with the start of the loop, the real
    /// continuation) and the pad adjusted until the final Ogg page's granule position equals the wanted length.</summary>
    /// <remarks>Measured on this encoder (decoded with both NVorbis and ffmpeg): the stream does not contain the first 1024 input
    /// samples (one long-block half is treated as pre-roll). Without compensation every file starts 21 ms late into its source,
    /// which clips the attack of one-shots. So a lead of that length is fed first (for whole-file loops: the end of the loop, what
    /// really precedes sample 0; otherwise silence), and the result is decoded and its offset against the source measured; the lead
    /// is corrected and the file re-encoded if the offset is not zero.</remarks>
    public static void WriteOgg(string path, St s, float quality, string title, bool loop, int sr = A.SR, int loopFrom = 0)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        int n = s.Len, lead = 1024; long gran = -1;
        for (int round = 0; round < 4; round++)
        {
            int extra = 0; bool written = false;
            for (int attempt = 0; attempt < 8 && !written; attempt++)
            {
                var src = new St(lead + n + extra); Array.Copy(s.L, 0, src.L, lead, n); Array.Copy(s.R, 0, src.R, lead, n);
                if (loop && loopFrom == 0) for (int i = 0; i < lead; i++) { int j = ((n - lead + i) % n + n) % n; src.L[i] = s.L[j]; src.R[i] = s.R[j]; }
                if (loop) for (int i = 0; i < extra; i++) { int j = loopFrom + i % (n - loopFrom); src.L[lead + n + i] = s.L[j]; src.R[lead + n + i] = s.R[j]; }
                using var ms = new MemoryStream();
                Encode(ms, src, quality, title, sr);
                var bytes = ms.ToArray(); gran = LastGranule(bytes);
                if (gran == n || (!loop && gran >= n)) { if (gran != n) SetLastGranule(bytes, n); File.WriteAllBytes(path, bytes); written = true; }
                else extra = Math.Max(0, extra + (int)(n - gran));
            }
            if (!written) throw new InvalidOperationException($"{title}: could not produce an OGG stream of exactly {n} samples (last granule position {gran})");
            if (n < sr / 4) return;                       // too short to measure reliably
            var (lag, corr) = OggLag(path, s, 2600);
            if (lag == 0 && corr > 0.8) return;
            if (corr <= 0.8) throw new InvalidOperationException($"{title}: decoded OGG does not match its source (correlation {corr:F2} at offset {lag})");
            lead = Math.Max(0, lead - lag);               // lag < 0: decoded is early, more lead needed
        }
        throw new InvalidOperationException($"{title}: could not align the OGG stream with its source");
    }

    /// <summary>Decodes a file just written and compares it with its source: codec error level, the largest single-sample error
    /// and where it is, and how far the decoded peak rose above the source peak. Catches encoder glitches (a pop inside a track).</summary>
    /// <summary>Time offset (samples) of the decoded file against its source and the correlation there; 0 and close to 1 when healthy.</summary>
    public static (int lag, double corr) OggLag(string path, St src, int range = 3000)
    {
        var (d, _) = ReadOgg(path); int w = Math.Min(A.SR, Math.Min(d.Len, src.Len) / 2), mid = Math.Min(d.Len, src.Len) / 2 - w / 2; int best = 0; double bc = -2;
        for (int lag = -range; lag <= range; lag++)
        {
            double ab = 0, aa = 0, bb = 0;
            for (int i = 0; i < w; i += 2) { int j = mid + i + lag; if (j < 0 || j >= d.Len) continue; double a = src.L[mid + i], b = d.L[j]; ab += a * b; aa += a * a; bb += b * b; }
            double c = ab / Math.Sqrt(aa * bb + 1e-20); if (c > bc) { bc = c; best = lag; }
        }
        return (best, bc);
    }

    public static (double snrDb, double worstErr, double worstAtSec, double peakRiseDb) VerifyOgg(string path, St src)
    {
        var (d, _) = ReadOgg(path); int n = Math.Min(d.Len, src.Len); double e2 = 0, s2 = 0, worst = 0; int at = 0;
        for (int i = 0; i < n; i++)
        {
            double el = d.L[i] - src.L[i], er = d.R[i] - src.R[i]; e2 += el * el + er * er; s2 += src.L[i] * src.L[i] + src.R[i] * src.R[i];
            double m = Math.Max(Math.Abs(el), Math.Abs(er)); if (m > worst) { worst = m; at = i; }
        }
        return (10 * Math.Log10(Math.Max(s2, 1e-20) / Math.Max(e2, 1e-20)), worst, (double)at / A.SR, A.ToDb(d.Peak()) - A.ToDb(src.Peak()));
    }

    /// <summary>Granule position (= total decodable samples) of the last Ogg page in a stream.</summary>
    public static long LastGranule(byte[] b) { int last = LastPage(b); return last < 0 ? -1 : BitConverter.ToInt64(b, last + 6); }
    static int LastPage(byte[] b)
    {
        int i = 0, last = -1;
        while (i + 27 <= b.Length)
        {
            if (b[i] != 'O' || b[i + 1] != 'g' || b[i + 2] != 'g' || b[i + 3] != 'S') { i++; continue; }
            last = i; int segs = b[i + 26], len = 0; if (i + 27 + segs > b.Length) break;
            for (int k = 0; k < segs; k++) len += b[i + 27 + k];
            i += 27 + segs + len;
        }
        return last;
    }
    /// <summary>Rewrites the final page's granule position (trims decoded output) and fixes the page CRC.</summary>
    static void SetLastGranule(byte[] b, long gran)
    {
        int p = LastPage(b); BitConverter.GetBytes(gran).CopyTo(b, p + 6);
        int segs = b[p + 26], len = 27 + segs; for (int k = 0; k < segs; k++) len += b[p + 27 + k];
        b[p + 22] = b[p + 23] = b[p + 24] = b[p + 25] = 0; uint crc = 0;
        for (int i = 0; i < len; i++) { crc ^= (uint)b[p + i] << 24; for (int k = 0; k < 8; k++) crc = (crc & 0x80000000) != 0 ? (crc << 1) ^ 0x04C11DB7 : crc << 1; }
        BitConverter.GetBytes(crc).CopyTo(b, p + 22);
    }

    static void Encode(Stream output, St s, float quality, string title, int sr)
    {
        var info = VorbisInfo.InitVariableBitRate(2, sr, quality);
        var ogg = new OggStream((int)(Rng.Hash(title) & 0x7FFFFFFF));
        var comments = new Comments();
        comments.AddTag("TITLE", title); comments.AddTag("ALBUM", "Party Elephant"); comments.AddTag("ENCODER", "PartyElephant PeAudio");
        ogg.PacketIn(HeaderPacketBuilder.BuildInfoPacket(info));
        ogg.PacketIn(HeaderPacketBuilder.BuildCommentsPacket(comments));
        ogg.PacketIn(HeaderPacketBuilder.BuildBooksPacket(info));
        Flush(ogg, output, true);
        var ps = ProcessingState.Create(info);
        var data = new[] { s.L, s.R }; const int Chunk = 4096; int n = s.Len;
        void Drain() { while (!ogg.Finished && ps.PacketOut(out OggPacket packet)) { ogg.PacketIn(packet); Flush(ogg, output, false); } }
        for (int at = 0; at < n; at += Chunk) { ps.WriteData(data, Math.Min(Chunk, n - at), at); Drain(); }
        ps.WriteEndOfStream(); Drain();
        Flush(ogg, output, true);
    }
    static void Flush(OggStream ogg, Stream output, bool force)
    {
        while (ogg.PageOut(out OggPage page, force)) { output.Write(page.Header, 0, page.Header.Length); output.Write(page.Body, 0, page.Body.Length); }
    }

    public static (St s, int sr) ReadOgg(string path)
    {
        using var vr = new NVorbis.VorbisReader(path);
        int ch = vr.Channels; long total = vr.TotalSamples; var l = new List<float>((int)Math.Max(0, total)); var r = new List<float>((int)Math.Max(0, total));
        var buf = new float[ch * 8192]; int got;
        while ((got = vr.ReadSamples(buf, 0, buf.Length)) > 0)
            for (int i = 0; i < got; i += ch) { l.Add(buf[i]); r.Add(ch > 1 ? buf[i + 1] : buf[i]); }
        long gran = LastGranule(File.ReadAllBytes(path));
        if (gran > 0 && l.Count > gran) { l.RemoveRange((int)gran, l.Count - (int)gran); r.RemoveRange((int)gran, r.Count - (int)gran); }
        return (new St(l.ToArray(), r.ToArray()), vr.SampleRate);
    }
}
