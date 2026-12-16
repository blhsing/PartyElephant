using System.Buffers.Binary;
using System.Text;
using Concentus;
using Concentus.Enums;

namespace PartyElephant.Online.Hosts;

/// <summary>
/// Encodes the speech service's raw PCM (s16le mono, 24 kHz) into an Opus-in-Ogg clip (RFC 7845) that every phone and
/// desktop browser plays with a plain <c>Audio</c> element or <c>decodeAudioData</c>. Pure C# (Concentus) plus a small Ogg
/// muxer, so the service needs no native library and no ffmpeg. About 3 kB per second of speech at 24 kbit/s.
/// </summary>
public static class OggOpus
{
    public const int DefaultBitrate = 24000;
    private const int FrameMs = 20;
    private const int PacketsPerPage = 50;          // one second of audio per page
    private const string Vendor = "PartyElephant Concentus";

    /// <summary>The Opus clip of <paramref name="pcm"/> (16-bit little-endian mono at <paramref name="rate"/> Hz).</summary>
    /// <param name="serial">The Ogg stream serial (any number; derive it from the clip id so the output is repeatable).</param>
    public static byte[] Encode(ReadOnlySpan<byte> pcm, int rate, int serial = 0x50450001, int bitrate = DefaultBitrate)
    {
        if (rate is not (8000 or 12000 or 16000 or 24000 or 48000)) throw new ArgumentOutOfRangeException(nameof(rate), "Opus input rate must be 8, 12, 16, 24 or 48 kHz");
        int samples = pcm.Length / 2;
        var pcm16 = new short[samples];
        for (int i = 0; i < samples; i++) pcm16[i] = BinaryPrimitives.ReadInt16LittleEndian(pcm.Slice(i * 2, 2));

        var enc = OpusCodecFactory.CreateEncoder(rate, 1, OpusApplication.OPUS_APPLICATION_VOIP);
        enc.Bitrate = bitrate;
        enc.SignalType = OpusSignal.OPUS_SIGNAL_VOICE;
        enc.Complexity = 8;
        int scale = 48000 / rate;
        int lookahead = Math.Max(0, enc.Lookahead);       // in input samples
        int preSkip = lookahead * scale;
        int frame = rate * FrameMs / 1000;

        using var ms = new MemoryStream(samples / 8 + 1024);
        var ogg = new OggPager(ms, serial);
        ogg.WritePage([Head(rate, preSkip)], 0, bos: true, eos: false);
        ogg.WritePage([Tags()], 0, bos: false, eos: false);

        var buf = new byte[4000];
        var block = new short[frame];
        var packets = new List<byte[]>(PacketsPerPage);
        long produced = 0;                                  // 48 kHz samples encoded so far (including padding)
        long endGranule = preSkip + (long)samples * scale;  // the decoder trims the padding of the last frame
        // the encoder delays the audio by its lookahead: encode that much silence more, so the end granule never runs past the packets
        int frames = Math.Max(1, (samples + lookahead + frame - 1) / frame);
        for (int f = 0; f < frames; f++)
        {
            int at = f * frame;
            int n = Math.Clamp(samples - at, 0, frame);
            Array.Clear(block);
            if (n > 0) Array.Copy(pcm16, at, block, 0, n);
            int len = enc.Encode(block, frame, buf, buf.Length);
            if (len < 0) throw new InvalidOperationException("opus encode failed: " + len);
            packets.Add(buf.AsSpan(0, len).ToArray());
            produced += frame * scale;
            bool last = f == frames - 1;
            if (packets.Count == PacketsPerPage || last)
            {
                ogg.WritePage(packets, last ? endGranule : Math.Min(produced, endGranule), bos: false, eos: last);
                packets.Clear();
            }
        }
        return ms.ToArray();
    }

    /// <summary>Milliseconds of audio in an Ogg Opus clip (last granule minus pre-skip), or null when it is not one.</summary>
    public static int? DurationMs(ReadOnlySpan<byte> ogg)
    {
        if (ogg.Length < 47 || !ogg[..4].SequenceEqual("OggS"u8)) return null;
        // pre-skip from the OpusHead packet of the first page
        int segs = ogg[26];
        int body = 27 + segs;
        if (ogg.Length < body + 19 || !ogg.Slice(body, 8).SequenceEqual("OpusHead"u8)) return null;
        int preSkip = BinaryPrimitives.ReadUInt16LittleEndian(ogg.Slice(body + 10, 2));
        long granule = -1;
        int pos = 0;
        while (pos + 27 <= ogg.Length && ogg.Slice(pos, 4).SequenceEqual("OggS"u8))
        {
            long g = BinaryPrimitives.ReadInt64LittleEndian(ogg.Slice(pos + 6, 8));
            int n = ogg[pos + 26];
            if (pos + 27 + n > ogg.Length) break;
            int size = 0;
            for (int i = 0; i < n; i++) size += ogg[pos + 27 + i];
            if (g >= 0) granule = g;
            pos += 27 + n + size;
        }
        if (granule < 0) return null;
        return (int)Math.Max(0, (granule - preSkip) / 48);
    }

    private static byte[] Head(int rate, int preSkip)
    {
        var h = new byte[19];
        "OpusHead"u8.CopyTo(h);
        h[8] = 1;                                                          // version
        h[9] = 1;                                                          // channels
        BinaryPrimitives.WriteUInt16LittleEndian(h.AsSpan(10), (ushort)preSkip);
        BinaryPrimitives.WriteUInt32LittleEndian(h.AsSpan(12), (uint)rate); // original input rate (informational)
        BinaryPrimitives.WriteInt16LittleEndian(h.AsSpan(16), 0);          // output gain
        h[18] = 0;                                                         // mapping family 0 (mono/stereo)
        return h;
    }

    private static byte[] Tags()
    {
        var vendor = Encoding.UTF8.GetBytes(Vendor);
        var t = new byte[8 + 4 + vendor.Length + 4];
        "OpusTags"u8.CopyTo(t);
        BinaryPrimitives.WriteUInt32LittleEndian(t.AsSpan(8), (uint)vendor.Length);
        vendor.CopyTo(t, 12);
        BinaryPrimitives.WriteUInt32LittleEndian(t.AsSpan(12 + vendor.Length), 0);
        return t;
    }

    /// <summary>Writes Ogg pages (RFC 3533): lacing, sequence numbers and the CRC.</summary>
    private sealed class OggPager(Stream output, int serial)
    {
        private uint _seq;

        public void WritePage(IReadOnlyList<byte[]> packets, long granule, bool bos, bool eos)
        {
            var lacing = new List<byte>();
            foreach (var p in packets)
            {
                int left = p.Length;
                while (left >= 255) { lacing.Add(255); left -= 255; }
                lacing.Add((byte)left);
            }
            if (lacing.Count > 255) throw new InvalidOperationException("too many segments for one Ogg page");
            int bodyLen = packets.Sum(p => p.Length);
            var page = new byte[27 + lacing.Count + bodyLen];
            "OggS"u8.CopyTo(page);
            page[4] = 0;
            page[5] = (byte)((bos ? 2 : 0) | (eos ? 4 : 0));
            BinaryPrimitives.WriteInt64LittleEndian(page.AsSpan(6), granule);
            BinaryPrimitives.WriteInt32LittleEndian(page.AsSpan(14), serial);
            BinaryPrimitives.WriteUInt32LittleEndian(page.AsSpan(18), _seq++);
            page[26] = (byte)lacing.Count;
            lacing.CopyTo(page, 27);
            int at = 27 + lacing.Count;
            foreach (var p in packets) { p.CopyTo(page, at); at += p.Length; }
            BinaryPrimitives.WriteUInt32LittleEndian(page.AsSpan(22), Crc(page));
            output.Write(page);
        }

        private static readonly uint[] Table = MakeTable();

        private static uint[] MakeTable()
        {
            var t = new uint[256];
            for (uint i = 0; i < 256; i++)
            {
                uint r = i << 24;
                for (int k = 0; k < 8; k++) r = (r & 0x80000000) != 0 ? (r << 1) ^ 0x04C11DB7 : r << 1;
                t[i] = r;
            }
            return t;
        }

        internal static uint Crc(ReadOnlySpan<byte> data)
        {
            uint crc = 0;
            foreach (byte b in data) crc = (crc << 8) ^ Table[((crc >> 24) & 0xFF) ^ b];
            return crc;
        }
    }
}
