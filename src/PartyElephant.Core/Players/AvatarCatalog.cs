using System.Text.Json;

namespace PartyElephant.Core;

/// <summary>Avatar ids from data/avatars.json (array of objects with an "id"), in file order.</summary>
public static class AvatarCatalog
{
    public static IReadOnlyList<string> LoadIds(string? path)
    {
        if (path is null || !File.Exists(path)) return [];
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            return doc.RootElement.EnumerateArray()
                .Select(e => e.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String ? id.GetString() : null)
                .Where(id => !string.IsNullOrEmpty(id)).Select(id => id!).Distinct().ToList();
        }
        catch (Exception) { return []; }
    }
}
