using System.Text.Json;

namespace PartyElephant.Core.Broadcast;

/// <summary>What the one-time import from Rushiamy did. No key is ever part of it.</summary>
public sealed record ImportResult(bool FileFound, IReadOnlyList<string> Slots, IReadOnlyList<string> KeysCopied, IReadOnlyList<string> KeysUnreadable, IReadOnlyList<string> AddressRejected)
{
    public static ImportResult NotFound { get; } = new(false, [], [], [], []);
    public bool Any => Slots.Count > 0;
}

/// <summary>
/// Party Elephant's own endpoint settings file (<c>endpoints.json</c> in the data folder, next to settings.json), plan 4.11.
/// Written atomically. API keys are stored only as DPAPI blobs (<see cref="IKeyProtector"/>); the plain key exists in memory
/// only while a request is built and is never logged. The store never reads another program's settings by itself:
/// <see cref="ImportFromRushiamy"/> runs only when the host presses the button.
/// </summary>
public sealed class EndpointStore
{
    private readonly IKeyProtector _protector;
    private readonly object _gate = new();
    private EndpointConfig _config;

    public string Path { get; }
    public EndpointConfig Config { get { lock (_gate) return _config; } }
    /// <summary>Raised after every change (on the thread that made it).</summary>
    public event Action? Changed;

    public EndpointStore(string path, IKeyProtector protector)
    {
        Path = path;
        _protector = protector;
        _config = Load();
    }

    private EndpointConfig Load()
    {
        try
        {
            if (!File.Exists(Path)) return new EndpointConfig().Normalized();
            return (JsonSerializer.Deserialize<EndpointConfig>(File.ReadAllText(Path), CoreJson.Options) ?? new EndpointConfig()).Normalized();
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return new EndpointConfig().Normalized(); }
    }

    public void Reload()
    {
        lock (_gate) _config = Load();
        Changed?.Invoke();
    }

    /// <summary>Edits the config (never touches keys: use <see cref="SetKey"/>), saves and raises <see cref="Changed"/>.</summary>
    public void Update(Func<EndpointConfig, EndpointConfig> edit)
    {
        lock (_gate)
        {
            // keys cannot be changed through Update: keep the stored blobs whatever the edit did
            var old = _config;
            var next = edit(old).Normalized();
            foreach (var id in SlotIds.All) next = next.With(id, next.Slot(id) with { ProtectedKey = old.Slot(id).ProtectedKey });
            _config = next;
            Save();
        }
        Changed?.Invoke();
    }

    /// <summary>Stores a key (null or empty removes it), encrypted for the current Windows user.</summary>
    public void SetKey(string slotId, string? plain)
    {
        lock (_gate)
        {
            string? blob = string.IsNullOrWhiteSpace(plain) ? null : _protector.Protect(plain.Trim());
            _config = _config.With(slotId, _config.Slot(slotId) with { ProtectedKey = blob });
            Save();
        }
        Changed?.Invoke();
    }

    public bool HasKey(string slotId) => Config.Slot(slotId).HasKey;

    /// <summary>The plain key for building one request; null when none is set or it cannot be decrypted. Never log the result.</summary>
    public string? GetKey(string slotId)
    {
        var blob = Config.Slot(slotId).ProtectedKey;
        return string.IsNullOrEmpty(blob) ? null : _protector.Unprotect(blob);
    }

    private void Save()
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(Path))!);
        var tmp = Path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(_config, CoreJson.Indented));
        File.Move(tmp, Path, overwrite: true);
    }

    // ------------------------------------------------------------------ one-time import

    public static string RushiamyPath() =>
        System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Rushiamy", "openai-model.json");

    /// <summary>
    /// Copies the endpoints, model names and keys Rushiamy has configured into this program's own settings (keys decrypted
    /// with the current user's DPAPI and encrypted again with this program's secret). The on/off switches are not copied:
    /// the host switches each slot on here. After this the two programs are independent. Only fields Rushiamy has filled
    /// overwrite ours.
    /// </summary>
    public ImportResult ImportFromRushiamy(string? path = null)
    {
        path ??= RushiamyPath();
        JsonElement root;
        try
        {
            if (!File.Exists(path)) return ImportResult.NotFound;
            using var doc = JsonDocument.Parse(File.ReadAllText(path), new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            root = doc.RootElement.Clone();
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return ImportResult.NotFound; }
        if (root.ValueKind != JsonValueKind.Object) return ImportResult.NotFound;

        string? Str(string name)
        {
            foreach (var p in root.EnumerateObject())
                if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase) && p.Value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(p.Value.GetString()))
                    return p.Value.GetString()!.Trim();
            return null;
        }

        var slots = new List<string>(); var copied = new List<string>(); var unreadable = new List<string>(); var rejected = new List<string>();
        void One(string id, string addressField, string modelField, string keyField)
        {
            string? address = Str(addressField), model = Str(modelField), blob = Str(keyField);
            if (address is null && model is null && blob is null) return;
            lock (_gate)
            {
                var s = _config.Slot(id);
                if (address is not null)
                {
                    if (EndpointAddress.Normalize(address) is null) rejected.Add(id); else s = s with { Address = address };
                }
                if (model is not null) s = s with { Model = model };
                if (blob is not null)
                {
                    string? plain = _protector is DpapiKeyProtector d ? d.Unprotect(blob, withEntropy: false) : _protector.Unprotect(blob);
                    if (plain is null) unreadable.Add(id);
                    else { s = s with { ProtectedKey = _protector.Protect(plain) }; copied.Add(id); }
                }
                _config = _config.With(id, s).Normalized();
                Save();
            }
            slots.Add(id);
        }
        One(SlotIds.OpenAi, "Endpoint", "Model", "ProtectedKey");
        One(SlotIds.Anthropic, "AnthropicEndpoint", "AnthropicModel", "AnthropicProtectedKey");
        if (slots.Count > 0) Changed?.Invoke();
        return new ImportResult(true, slots, copied, unreadable, rejected);
    }
}
