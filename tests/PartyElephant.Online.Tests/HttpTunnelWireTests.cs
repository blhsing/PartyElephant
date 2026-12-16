using System.Security.Cryptography;
using Tmc.InternetTunnel;

namespace PartyElephant.Online.Tests;

/// <summary>The tunnel's HTTP transport framing (Tunnel/HttpTunnelWire.cs): byte offsets, acknowledgements, resends.</summary>
public class HttpTunnelWireTests
{
    private static async Task<byte[]> ReadExactly(TunnelReceiveBuffer r, int count)
    {
        var result = new byte[count];
        var got = 0;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (got < count)
        {
            var n = await r.ReadAsync(result.AsMemory(got), timeout.Token);
            if (n == 0) break;
            got += n;
        }
        return result[..got];
    }

    [Fact]
    public async Task Ranges_in_any_order_and_repeated_come_out_once_in_order()
    {
        var data = RandomNumberGenerator.GetBytes(10_000);
        var r = new TunnelReceiveBuffer();
        // pieces of 1000 bytes, delivered shuffled, each one twice, plus overlapping and stale ranges
        var pieces = Enumerable.Range(0, 10).Select(i => (Offset: i * 1000L, Len: 1000)).ToList();
        var order = pieces.Concat(pieces).OrderBy(_ => Random.Shared.Next()).ToList();
        order.Insert(3, (500, 2000));
        foreach (var (offset, len) in order)
            Assert.True(await r.AcceptAsync(offset, data.AsMemory((int)offset, len), CancellationToken.None));
        Assert.Equal(10_000, r.Received);
        Assert.Equal(data, await ReadExactly(r, 10_000));
        Assert.True(await r.AcceptAsync(0, data.AsMemory(0, 1000), CancellationToken.None));   // late repeat: ignored
        r.Complete();
        Assert.Equal(0, await r.ReadAsync(new byte[10], CancellationToken.None));
    }

    [Fact]
    public async Task A_zero_byte_read_waits_for_data_and_leaves_it_unread()
    {
        var r = new TunnelReceiveBuffer();
        var wait = r.ReadAsync(Memory<byte>.Empty, CancellationToken.None).AsTask();
        await Task.Delay(50);
        Assert.False(wait.IsCompleted);
        await r.AcceptAsync(0, new byte[] { 1, 2, 3 }, CancellationToken.None);
        Assert.Equal(0, await wait.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Equal(0, await r.ReadAsync(Memory<byte>.Empty, CancellationToken.None));    // still there
        Assert.Equal(new byte[] { 1, 2, 3 }, await ReadExactly(r, 3));
    }

    [Fact]
    public async Task Sender_keeps_bytes_until_acknowledged_and_resends_after_rewind()
    {
        var s = new TunnelSendBuffer();
        var data = RandomNumberGenerator.GetBytes(300);
        await s.WriteAsync(data, CancellationToken.None);
        var a = s.Claim(100)!.Value;
        var b = s.Claim(100)!.Value;
        Assert.Equal((0L, 100L), (a.Offset, b.Offset));
        Assert.Equal(data[..100], a.Data);
        s.Ack(100);                       // a arrived, b's answer was lost
        Assert.True(s.Stalled >= TimeSpan.Zero);
        s.Rewind();
        var again = s.Claim(1000)!.Value;
        Assert.Equal(100, again.Offset);
        Assert.Equal(data[100..], again.Data);
        Assert.Null(s.Claim(1000));
        s.Ack(5000);                      // impossible: ignored
        Assert.Equal(100, s.Acked);
        s.Ack(300);
        Assert.Equal(300, s.Written);
        Assert.False(s.HasUnsent);
        s.Fail();
        await Assert.ThrowsAsync<IOException>(async () => await s.WriteAsync(new byte[1], CancellationToken.None));
    }

    [Fact]
    public async Task Writers_wait_while_the_buffer_is_full()
    {
        var s = new TunnelSendBuffer(capacity: 1000);
        await s.WriteAsync(new byte[1000], CancellationToken.None);
        var blocked = s.WriteAsync(new byte[10], CancellationToken.None).AsTask();
        await Task.Delay(50);
        Assert.False(blocked.IsCompleted);
        s.Claim(1000);
        s.Ack(500);
        await blocked.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(1010, s.Written);
    }

    [Fact]
    public async Task Two_buffers_carry_a_stream_through_a_lossy_reordering_link()
    {
        var data = RandomNumberGenerator.GetBytes(200_000);
        var s = new TunnelSendBuffer(capacity: 64 * 1024);
        var r = new TunnelReceiveBuffer();
        var writer = Task.Run(async () => { for (var i = 0; i < data.Length; i += 7000) await s.WriteAsync(data.AsMemory(i, Math.Min(7000, data.Length - i)), CancellationToken.None); });
        var reader = ReadExactly(r, data.Length);
        var rng = new Random(7);
        var inFlight = new List<(long, byte[])>();
        while (r.Received < data.Length)
        {
            while (s.Claim(4096) is { } c) inFlight.Add(c);
            if (inFlight.Count == 0) { s.Rewind(); await Task.Yield(); continue; }
            var pick = rng.Next(inFlight.Count);
            var (offset, bytes) = inFlight[pick];
            inFlight.RemoveAt(pick);
            if (rng.Next(5) == 0) { s.Rewind(); continue; }                       // lost: the sender learns and resends
            await r.AcceptAsync(offset, bytes, CancellationToken.None);
            if (rng.Next(4) == 0) await r.AcceptAsync(offset, bytes, CancellationToken.None);   // repeated
            s.Ack(r.Received);
        }
        await writer;
        Assert.Equal(data, await reader);
    }
}
