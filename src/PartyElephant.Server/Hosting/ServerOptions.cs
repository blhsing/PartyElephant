namespace PartyElephant.Server.Hosting;

/// <summary>Command-line options of the laptop server.</summary>
public sealed record ServerOptions
{
    /// <summary>--dev: enable the dev phone transport (plain WebSocket + web/play on 127.0.0.1:47801).</summary>
    public bool Dev { get; init; }
    /// <summary>--bots N: ensure N bot players in the lobby at launch.</summary>
    public int Bots { get; init; }
    /// <summary>--data &lt;dir&gt;: data folder (default %LOCALAPPDATA%\PartyElephant).</summary>
    public string DataDir { get; init; } = DefaultDataDir();
    /// <summary>--no-network: never touch the hotspot (INetworkControl is replaced by a null object).</summary>
    public bool NoNetwork { get; init; }
    /// <summary>--fresh: ignore autosave.json at launch.</summary>
    public bool Fresh { get; init; }
    /// <summary>--display-port N (default 47800).</summary>
    public int DisplayPort { get; init; } = 47800;
    /// <summary>--dev-port N (default 47801).</summary>
    public int DevPort { get; init; } = 47801;
    /// <summary>--web &lt;dir&gt;: phone page folder served by the dev transport (default: web/play found upward).</summary>
    public string? WebRoot { get; init; }
    /// <summary>--pop-itemtest: Jingle Pop matches run the item play-test (every item and talent in turn; dev and screenshots).</summary>
    public bool PopItemTest { get; init; }
    /// <summary>--seed N (dev only): fixed session seed so autoplay matches repeat (screenshots in several languages).</summary>
    public int? Seed { get; init; }
    /// <summary>--label-style name|badge: sets the host setting labelStyle at start (screenshots of both looks; it is remembered like any setting change).</summary>
    public PartyElephant.Core.LabelStyle? LabelStyle { get; init; }
    /// <summary>--rally-time day|sunset|night|random: sets the host setting rallyTimeOfDay at start (screenshots and fps checks of each light; it is remembered like any setting change).</summary>
    public PartyElephant.Core.RallyTimeOfDay? RallyTime { get; init; }
    /// <summary>--fake-prices: gift price lookups answer a fixed 3-item estimate after 3 s, no Codex (dev, tests and screenshots).</summary>
    public bool FakePrices { get; init; }

    public static string DefaultDataDir() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PartyElephant");

    public static ServerOptions Parse(string[] args)
    {
        var o = new ServerOptions();
        for (int i = 0; i < args.Length; i++)
        {
            string a = args[i];
            string? Next() => i + 1 < args.Length ? args[++i] : throw new ArgumentException($"{a} needs a value");
            o = a switch
            {
                "--dev" => o with { Dev = true },
                "--bots" => o with { Bots = Math.Clamp(int.Parse(Next()!), 0, 36) },
                "--data" => o with { DataDir = Path.GetFullPath(Next()!) },
                "--no-network" => o with { NoNetwork = true },
                "--fresh" => o with { Fresh = true },
                "--pop-itemtest" => o with { PopItemTest = true },
                "--fake-prices" => o with { FakePrices = true },
                "--seed" => o with { Seed = int.Parse(Next()!) },
                "--label-style" => o with { LabelStyle = Enum.TryParse<PartyElephant.Core.LabelStyle>(Next(), true, out var ls) ? ls : null },
                "--rally-time" => o with { RallyTime = Enum.TryParse<PartyElephant.Core.RallyTimeOfDay>(Next(), true, out var rt) ? rt : null },
                "--display-port" => o with { DisplayPort = int.Parse(Next()!) },
                "--dev-port" => o with { DevPort = int.Parse(Next()!) },
                "--web" => o with { WebRoot = Path.GetFullPath(Next()!) },
                _ => o, // unknown arguments are ignored (other modules may read their own)
            };
        }
        return o;
    }

    /// <summary>web/play folder: --web, else the first "web/play" found walking up from the app and working folders.</summary>
    /// <summary>Folder of this source file at build time (lets a private build output find the repo's web/play).</summary>
    private static string SourceDir([System.Runtime.CompilerServices.CallerFilePath] string path = "") =>
        Path.GetDirectoryName(path) ?? "";

    public string? ResolveWebRoot()
    {
        if (WebRoot is not null) return Directory.Exists(WebRoot) ? WebRoot : null;
        return FindUpward(Path.Combine("web", "play"), directory: true);
    }

    /// <summary>game/assets/minigames (the TV's glb models, served to the phone's full 3D views at /models/), found upward (repo checkout).</summary>
    public string? ResolveModelsRoot() => FindUpward(Path.Combine("game", "assets", "minigames"), directory: true);

    /// <summary>data/avatars.json (avatar catalog), found next to the exe or upward (repo checkout).</summary>
    public string? ResolveAvatarCatalog() => FindUpward(Path.Combine("data", "avatars.json"), directory: false);

    /// <summary>models\{file} (ONNX model fetched by tools\fetch-models.ps1), next to the exe or upward (repo checkout).</summary>
    public string? ResolveModel(string file) => FindUpward(Path.Combine("models", file), directory: false);

    /// <summary>A file or folder next to the exe or upward (repo checkout).</summary>
    public string? Resolve(string relative, bool directory) => FindUpward(relative, directory);

    private static string? FindUpward(string relative, bool directory)
    {
        foreach (var start in new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory(), SourceDir() })
        {
            for (var d = new DirectoryInfo(start); d is not null; d = d.Parent)
            {
                var candidate = Path.Combine(d.FullName, relative);
                if (directory ? Directory.Exists(candidate) : File.Exists(candidate)) return candidate;
            }
        }
        return null;
    }
}
