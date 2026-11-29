using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading.Tasks;
using Godot;

namespace PartyElephant.Game;

/// <summary>
/// Gift photos from the server (<c>GET http://127.0.0.1:47800/photos/{giftId}.jpg?size=thumb|full&amp;v=N</c>,
/// PROTOCOL §3) as Godot textures, cached per (gift, size, photoVersion). Call from the main thread:
/// <code>var tex = await Photos.Get(gift.GiftId, full: false, gift.PhotoVersion); if (tex != null) rect.Texture = tex;</code>
/// Returns null when the photo does not exist (yet) or the server is unreachable.
/// </summary>
public static class Photos
{
    private static readonly System.Net.Http.HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };
    private static readonly Dictionary<string, Texture2D?> Cache = new();
    private static readonly Dictionary<string, Task<Texture2D?>> InFlight = new();
    private const int MaxCached = 256;

    public static string BaseUrl
    {
        get
        {
            // hello.photoUrl is a template like http://127.0.0.1:47800/photos/{giftId}.jpg?size=thumb
            var t = GameClient.Instance?.Hello?.PhotoUrl;
            if (!string.IsNullOrEmpty(t) && t.IndexOf("/photos/", StringComparison.Ordinal) is int i and > 0) return t[..i];
            return "http://127.0.0.1:" + (Args.Int("display-port") ?? ServerProcess.DisplayPort);
        }
    }

    public static string Url(string giftId, bool full, int version = 0) =>
        $"{BaseUrl}/photos/{Uri.EscapeDataString(giftId)}.jpg?size={(full ? "full" : "thumb")}&v={version}";

    public static Task<Texture2D?> Get(string giftId, bool full = false, int version = 0)
    {
        string key = $"{giftId}|{full}|{version}";
        if (Cache.TryGetValue(key, out var hit)) return Task.FromResult(hit);
        if (InFlight.TryGetValue(key, out var running)) return running;
        var task = Fetch(key, Url(giftId, full, version));
        InFlight[key] = task;
        return task;
    }

    private static async Task<Texture2D?> Fetch(string key, string url)
    {
        Texture2D? tex = null;
        try
        {
            using var resp = await Http.GetAsync(url);
            if (resp.IsSuccessStatusCode)
            {
                var bytes = await resp.Content.ReadAsByteArrayAsync();
                var img = await Task.Run(() =>
                {
                    var i = new Image();
                    return i.LoadJpgFromBuffer(bytes) == Error.Ok ? i : null;
                });
                if (img is not null) tex = ImageTexture.CreateFromImage(img);
            }
        }
        catch (Exception e) { Log.Warn("photos", $"{url}: {e.Message}"); }
        InFlight.Remove(key);
        if (tex is not null)
        {
            if (Cache.Count >= MaxCached) Cache.Clear();
            Cache[key] = tex;
        }
        return tex;
    }

    /// <summary>Drops cached textures of one gift (all versions), e.g. after a retake.</summary>
    public static void Forget(string giftId)
    {
        var drop = new List<string>();
        foreach (var k in Cache.Keys) if (k.StartsWith(giftId + "|", StringComparison.Ordinal)) drop.Add(k);
        foreach (var k in drop) Cache.Remove(k);
    }
}
