using PartyElephant.Core.Broadcast;

namespace PartyElephant.Server.Online;

/// <summary>
/// The online service's host key (<c>X-PE-Host-Key</c>), entered once in Settings: encrypted with DPAPI for the current Windows user in
/// <c>onlinehostkey.dat</c> in the data folder, never sent to a display or a phone. The environment variable <see cref="EnvName"/> overrides it
/// (set by the coordinator on a test machine). Without a protector (not Windows) the key is kept in memory only. Thread-safe.
/// </summary>
public sealed class HostKeyStore
{
    public const string EnvName = "PARTYELEPHANT_ONLINE_HOST_KEY";
    public const int MaxLength = 512;

    private readonly string _path;
    private readonly IKeyProtector? _protector;
    private readonly Func<string, string?> _env;
    private readonly object _gate = new();
    private string? _key;
    private bool _loaded;

    public HostKeyStore(string dataDir, IKeyProtector? protector, Func<string, string?>? env = null)
    {
        _path = Path.Combine(dataDir, "onlinehostkey.dat");
        _protector = protector;
        _env = env ?? Environment.GetEnvironmentVariable;
    }

    /// <summary>DPAPI on Windows, none elsewhere.</summary>
    public static IKeyProtector? DefaultProtector() => OperatingSystem.IsWindows() ? new DpapiKeyProtector() : null;

    /// <summary>"env", "stored" or null (no key).</summary>
    public string? Source
    {
        get
        {
            if (_env(EnvName) is { Length: > 0 }) return "env";
            return Stored() is null ? null : "stored";
        }
    }

    public bool IsSet => Get() is not null;

    public string? Get() => _env(EnvName) is { Length: > 0 } e ? e.Trim() : Stored();

    private string? Stored()
    {
        lock (_gate)
        {
            if (_loaded) return _key;
            _loaded = true;
            try
            {
                if (_protector is not null && File.Exists(_path)) _key = _protector.Unprotect(File.ReadAllText(_path).Trim());
            }
            catch (Exception) { _key = null; }
            return _key;
        }
    }

    /// <summary>Stores (or with an empty value forgets) the key. False when it is too long.</summary>
    public bool Set(string? key)
    {
        key = key?.Trim();
        if (key is { Length: > MaxLength }) return false;
        lock (_gate)
        {
            _loaded = true;
            _key = string.IsNullOrEmpty(key) ? null : key;
            try
            {
                if (_key is null) { if (File.Exists(_path)) File.Delete(_path); }
                else if (_protector is not null)
                {
                    var tmp = _path + ".tmp";
                    File.WriteAllText(tmp, _protector.Protect(_key));
                    File.Move(tmp, _path, overwrite: true);
                }
            }
            catch (Exception) { /* kept in memory for this run */ }
            return true;
        }
    }
}
