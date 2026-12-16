namespace PartyElephant.Online.Auth;

/// <summary>
/// Development only (environment Development and the section <c>Online:DevAccounts</c> present): a stand-in for DirectoryLookup
/// so the pages can be tried locally. Each entry is <c>"&lt;employeeId&gt;": "&lt;password&gt;|&lt;display name&gt;"</c>; the account may be
/// the id, TMCNET\id or anything before an '@' equal to the id. Never used in production (the service runs as Production).
/// </summary>
public sealed class DevDirectory(IReadOnlyDictionary<string, (string Password, string Name)> accounts) : IDirectoryClient
{
    public bool Enabled => true;

    public static DevDirectory? From(IConfiguration config, IHostEnvironment env)
    {
        if (!env.IsDevelopment()) return null;
        var section = config.GetSection("Online:DevAccounts");
        var map = new Dictionary<string, (string, string)>(StringComparer.OrdinalIgnoreCase);
        foreach (var c in section.GetChildren())
        {
            var v = c.Value ?? "";
            int bar = v.IndexOf('|');
            map[c.Key] = bar < 0 ? (v, c.Key) : (v[..bar], v[(bar + 1)..]);
        }
        return map.Count == 0 ? null : new DevDirectory(map);
    }

    public Task<DirectoryResult> VerifyAsync(string account, string password, CancellationToken ct)
    {
        var id = account.Trim();
        if (id.LastIndexOf('\\') is var i and >= 0) id = id[(i + 1)..];
        if (id.IndexOf('@') is var at and > 0) id = id[..at];
        if (id.Equals("slow", StringComparison.OrdinalIgnoreCase)) return Task.FromResult(new DirectoryResult(DirectoryOutcome.Unavailable));
        return Task.FromResult(accounts.TryGetValue(id, out var a) && a.Password == password
            ? new DirectoryResult(DirectoryOutcome.Valid, new DirectoryUser(id, a.Name, @"TMCNET\" + id))
            : new DirectoryResult(DirectoryOutcome.Invalid));
    }
}
