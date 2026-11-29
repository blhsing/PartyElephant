using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using PartyElephant.Core;

namespace PartyElephant.Game.Ui;

/// <summary>
/// Gift photo auto-crop (PLAN §5 "Auto-crop", PROTOCOL §3): the server crops every gift photo to the gift and keeps
/// the original; the host may switch each gift between the two with <c>giftCrop{giftId, use}</c>. Gift views and
/// history gifts carry <c>Cropped</c> (the crop is shown) and <c>Crop</c> (rectangle; null = no crop to switch to).
/// A switch bumps <c>photoVersion</c>, so the normal photo cache refreshes by itself.
/// </summary>
public static class GiftCrop
{
    public const string Command = "giftCrop";

    public static bool Using(GiftView g) => g.Cropped;
    public static bool Available(GiftView g) => g.Crop is not null;
    public static bool Using(HistoryGift g) => g.Cropped;
    public static bool Available(HistoryGift g) => g.Crop is not null;

    /// <summary>Host: use the auto-crop (true) or show the original (false).</summary>
    public static Task<HostReply> Set(string giftId, bool use) => GameClient.Instance.Request(Command, new { giftId, use });

    /// <summary>Label of the switch: what pressing it will do.</summary>
    public static string ButtonText(bool usingCrop) => I18n.T(usingCrop ? "crop.showOriginal" : "crop.useCrop");

    /// <summary>Error text of a refused switch.</summary>
    public static string Error(HostReply r) => I18n.T(r.Error == "noCrop" ? "crop.noCrop" : "common.failed");

    private static readonly System.Net.Http.HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };
    private static readonly Dictionary<string, Texture2D> HistoryCache = new();

    /// <summary>
    /// A photo of a finished game in the variant its history record names (<c>&amp;crop=1|0</c> forces it; without
    /// it the server serves the variant of the game in progress). Cached per (photo, size, variant).
    /// </summary>
    public static async Task<Texture2D?> HistoryPhoto(string photoId, bool full, bool cropped)
    {
        string key = $"{photoId}|{full}|{cropped}";
        if (HistoryCache.TryGetValue(key, out var hit)) return hit;
        string url = $"{Photos.BaseUrl}/photos/{Uri.EscapeDataString(photoId)}.jpg?size={(full ? "full" : "thumb")}&crop={(cropped ? 1 : 0)}";
        try
        {
            using var resp = await Http.GetAsync(url);
            if (!resp.IsSuccessStatusCode) return null;
            var bytes = await resp.Content.ReadAsByteArrayAsync();
            var img = new Image();
            if (img.LoadJpgFromBuffer(bytes) != Godot.Error.Ok) return null;
            var tex = ImageTexture.CreateFromImage(img);
            if (HistoryCache.Count > 128) HistoryCache.Clear();
            HistoryCache[key] = tex;
            return tex;
        }
        catch (Exception e)
        {
            Log.Warn("photos", $"{url}: {e.Message}");
            return null;
        }
    }

    public static void ForgetHistory() => HistoryCache.Clear();
}
