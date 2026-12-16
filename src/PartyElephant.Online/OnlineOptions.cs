namespace PartyElephant.Online;

/// <summary>
/// Service options (configuration section "Online"; docs/ONLINE_CONTRACT.md "Hosting"). Secrets are not here: they are read
/// from the configuration keys of the contract (<c>Directory:Key</c>, <c>Cookie:Key</c>, <c>Host:Key</c>, <c>Tts:Key</c>,
/// <c>Internet:Key</c>, <c>Writer:*</c>), filled from <c>secrets.json</c> in <see cref="DataDir"/>, user secrets or environment
/// variables (prefix <c>PEONLINE_</c>, e.g. <c>PEONLINE_Directory__Key</c>).
/// </summary>
public sealed class OnlineOptions
{
    public const string Section = "Online";
    public const string DefaultDataDir = @"C:\ProgramData\AIServices\PartyElephantOnline";

    /// <summary>Data, secrets and SQLite (contract: <c>C:\ProgramData\AIServices\PartyElephantOnline\</c>).</summary>
    public string DataDir { get; set; } = DefaultDataDir;
    /// <summary>Kestrel address (contract: http://127.0.0.1:18130). Tests use port 0.</summary>
    public string Url { get; set; } = "http://127.0.0.1:18130";
    /// <summary>Path base of every route (contract: /PartyElephant).</summary>
    public string PathBase { get; set; } = "/PartyElephant";
    /// <summary>The phone page (web/play). Null: <c>play</c> next to the binary, else found upward (repo checkout).</summary>
    public string? WebRoot { get; set; }
    /// <summary>game/assets/minigames for the phone's 3D views at /models/. Null: <c>models</c> next to the binary, else upward.</summary>
    public string? ModelsRoot { get; set; }
    /// <summary>data/avatars.json (the bots' avatars). Null: found next to the binary or upward.</summary>
    public string? AvatarCatalog { get; set; }
    /// <summary>Admin UI files (another helper's <c>wwwroot-admin</c>). Null: next to the binary or the project folder.</summary>
    public string? AdminRoot { get; set; }

    /// <summary>Employee ids allowed into the admin API (empty: the default, 902216).</summary>
    public string[] Admins { get; set; } = [];
    public static readonly string[] DefaultAdmins = ["902216"];
    public bool IsAdmin(string employeeId) => (Admins.Length > 0 ? Admins : DefaultAdmins).Contains(employeeId);
    /// <summary>Players must sign in with their TMC account (the online service's setting; on).</summary>
    public bool RequireTmcAuth { get; set; } = true;
    /// <summary>DirectoryLookup base address (its key is the secret <c>Directory:Key</c>).</summary>
    public string DirectoryUrl { get; set; } = "http://172.16.10.192:18700/";
    /// <summary>Sign-in cookie lifetime.</summary>
    public int CookieDays { get; set; } = 60;

    /// <summary>Ignore the autosave (start a fresh session).</summary>
    public bool Fresh { get; set; }
    /// <summary>Run the 60 Hz loop thread (tests drive <c>OnlineGameHost.Step</c> themselves when false).</summary>
    public bool RunLoop { get; set; } = true;
    /// <summary>Session seed (tests).</summary>
    public int? Seed { get; set; }

    public string ResolveDataDir() => Path.GetFullPath(DataDir);

    public string? ResolveWebRoot() => WebRoot is not null ? (Directory.Exists(WebRoot) ? WebRoot : null)
        : FindUpward("play", true, besideOnly: true) ?? FindUpward(Path.Combine("web", "play"), true);

    public string? ResolveModelsRoot() => ModelsRoot is not null ? (Directory.Exists(ModelsRoot) ? ModelsRoot : null)
        : FindUpward("models", true, besideOnly: true) ?? FindUpward(Path.Combine("game", "assets", "minigames"), true);

    public string? ResolveAvatarCatalog() => AvatarCatalog ?? FindUpward(Path.Combine("data", "avatars.json"), false);

    public string? ResolveAdminRoot() => AdminRoot is not null ? (Directory.Exists(AdminRoot) ? AdminRoot : null)
        : FindUpward("wwwroot-admin", true, besideOnly: true) ?? FindUpward(Path.Combine("src", "PartyElephant.Online", "wwwroot-admin"), true);

    private static string SourceDir([System.Runtime.CompilerServices.CallerFilePath] string path = "") => Path.GetDirectoryName(path) ?? "";

    private static string? FindUpward(string relative, bool directory, bool besideOnly = false)
    {
        var starts = besideOnly ? new[] { AppContext.BaseDirectory } : new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory(), SourceDir() };
        foreach (var start in starts)
        {
            for (var d = new DirectoryInfo(start); d is not null; d = besideOnly ? null : d.Parent)
            {
                var candidate = Path.Combine(d.FullName, relative);
                if (directory ? Directory.Exists(candidate) : File.Exists(candidate)) return candidate;
            }
        }
        return null;
    }
}
