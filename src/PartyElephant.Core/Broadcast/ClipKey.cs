using System.Security.Cryptography;
using System.Text;

namespace PartyElephant.Core.Broadcast;

/// <summary>
/// The identity of a rendered speech clip (plan 4.9): sha256 over voice id, delivery level, service language, the exact
/// text sent to the speech service and the voice description version. Same inputs, same clip; editing a voice's
/// description (or bumping <c>version</c> in voices.json) changes the key, so stale clips are never played.
/// </summary>
public static class ClipKey
{
    private const char Sep = '\u001f';

    /// <param name="voiceId">The catalogue id sent to /speak.</param>
    /// <param name="level">Delivery level.</param>
    /// <param name="lang">The service language code ("zh" or "en").</param>
    /// <param name="text">Exactly the text sent to /speak (after the group-spelling replacement).</param>
    /// <param name="voiceVersion">See <see cref="VoiceVersion"/>; empty when the voice is not in the catalogue.</param>
    public static string Compute(string voiceId, Delivery level, string lang, string text, string voiceVersion)
    {
        string joined = string.Join(Sep, "pe-clip-1", voiceId, level.ToString().ToLowerInvariant(), lang, voiceVersion, text);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(joined))).ToLowerInvariant();
    }

    /// <summary>
    /// The description version of a voice at a level: the catalogue's <c>version</c> plus a short hash of the exact
    /// description and delivery phrase the model is given, so a text edit invalidates that voice's clips even when nobody
    /// bumps the file version.
    /// </summary>
    public static string VoiceVersion(VoiceCatalogue catalogue, HostVoice voice, Delivery level, string lang)
    {
        string instructions = voice.Instructions(level, lang);
        string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(instructions)))[..12].ToLowerInvariant();
        return $"{catalogue.Version}.{hash}";
    }

    public static bool IsValid(string? key) =>
        key is { Length: 64 } && key.All(c => c is (>= '0' and <= '9') or (>= 'a' and <= 'f'));
}
