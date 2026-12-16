namespace Tmc.InternetTunnel;

/// <summary>
/// Debug counters of the HTTP transport over every session of this process (the online admin health line "tunnel"):
/// upload round trips over the last minute (they show stalls on the way: proxy, front end, the front's instance), requests,
/// failures, resends and the connections the HTTP client opened (each one a CONNECT and TLS handshake through the proxy).
/// </summary>
public static class HttpTunnelStats
{
    private static readonly object Gate = new();
    private static readonly Queue<(long At, int Ms)> Uploads = new();
    private static long _posts, _downs, _dataDowns, _postDowns, _failures, _rewinds, _connections;

    public static long Posts => Interlocked.Read(ref _posts);
    public static long Downs => Interlocked.Read(ref _downs);
    public static long Failures => Interlocked.Read(ref _failures);
    public static long Connections => Interlocked.Read(ref _connections);

    internal static void Upload(double ms)
    {
        Interlocked.Increment(ref _posts);
        var now = Environment.TickCount64;
        lock (Gate)
        {
            Uploads.Enqueue((now, (int)ms));
            while (Uploads.Count > 0 && (now - Uploads.Peek().At > 60_000 || Uploads.Count > 20_000)) Uploads.Dequeue();
        }
    }

    internal static void Download(bool withData, bool post)
    {
        Interlocked.Increment(ref _downs);
        if (withData) Interlocked.Increment(ref _dataDowns);
        if (post) Interlocked.Increment(ref _postDowns);
    }

    internal static void Failure() => Interlocked.Increment(ref _failures);
    internal static void Rewound() => Interlocked.Increment(ref _rewinds);
    internal static void Connected() => Interlocked.Increment(ref _connections);

    /// <summary>"POST p50 49 / p90 60 / max 1200 ms, 3 over 300 ms (last minute); 1234 POSTs, 567 downloads, 2 failures, 0 resends, 9 connections".</summary>
    public static string Summary()
    {
        int[] ms;
        var now = Environment.TickCount64;
        lock (Gate) ms = Uploads.Where(u => now - u.At <= 60_000).Select(u => u.Ms).Order().ToArray();
        var recent = ms.Length == 0 ? "no POST in the last minute"
            : $"POST p50 {ms[ms.Length / 2]} / p90 {ms[Math.Min(ms.Length - 1, ms.Length * 9 / 10)]} / max {ms[^1]} ms, {ms.Count(m => m > 300)} over 300 ms (last minute)";
        return $"{recent}; {Posts} POSTs, {Downs} downloads ({Interlocked.Read(ref _dataDowns)} with data, {Interlocked.Read(ref _postDowns)} by POST), {Failures} failures, "
            + $"{Interlocked.Read(ref _rewinds)} resends, {Connections} connections opened";
    }

}
