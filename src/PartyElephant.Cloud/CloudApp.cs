using System.IO.Compression;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.FileProviders;
using PartyElephant.Cloud.Bridge;
using PartyElephant.Cloud.Tunnel;
using PartyElephant.Online;

namespace PartyElephant.Cloud;

/// <summary>
/// The Azure app: the phone page, models and audio, the laptop rooms' relay (<see cref="Endpoints"/>) and Party Elephant Online,
/// which is served one of two ways (<c>Online:Mode</c>, docs/AZURE_GAME_SERVER_PLAN.md):
/// <list type="bullet">
/// <item><c>tunnel</c> (the default): <c>/online</c>, <c>/api/online</c> and <c>/admin</c> are forwarded to the service on aiservices
///   through the internet tunnel (<see cref="TunnelFront"/>);</item>
/// <item><c>local</c>: this process hosts the game itself (<see cref="OnlineApp.AddOnlineGame"/>, <see cref="OnlineApp.MapOnlineGame"/>):
///   the 60 Hz loop, the WebSocket, the API, the admin and the player store, with sign-in and voices through the intranet bridge.</item>
/// </list>
/// Cutover and rollback are that one setting (in appsettings.Local.json, written by deploy\deploy-azure.ps1 -OnlineMode).
/// </summary>
public static class CloudApp
{
    public const string TunnelMode = "tunnel", LocalMode = "local";

    // The phone page (web/play) is copied into "play" of the build/publish output. When run from the source tree
    // (dotnet run), fall back to the repo's web/play so edits show up without a rebuild.
    private static string? FindWebRoot(string contentRoot)
    {
        var env = Environment.GetEnvironmentVariable("PE_WEBROOT");
        if (!string.IsNullOrEmpty(env) && Directory.Exists(env)) return env;
        foreach (var c in new[]
                 {
                     Path.Combine(contentRoot, "play"),                                       // published app
                     Path.GetFullPath(Path.Combine(contentRoot, "..", "..", "web", "play")),  // dotnet run in the repo
                     Path.Combine(AppContext.BaseDirectory, "play"),                          // build output
                 })
            if (Directory.Exists(c)) return c;
        return null;
    }

    // The 3D views' full models (web/play/js/models3d.js, docs/PHONE_MODELS.md) are served at /models/: published inside play/models (copied from
    // game/assets/minigames by the csproj and deploy\deploy-azure.ps1), else the repo's game/assets/minigames when run from the source tree.
    private static string? FindModelsRoot(string? webRoot, string contentRoot)
    {
        if (webRoot is not null && Directory.Exists(Path.Combine(webRoot, "models"))) return null;          // inside the web root already
        foreach (var start in new[] { contentRoot, AppContext.BaseDirectory })
            for (var d = new DirectoryInfo(start); d is not null; d = d.Parent)
            {
                var c = Path.Combine(d.FullName, "game", "assets", "minigames");
                if (Directory.Exists(c)) return c;
            }
        return null;
    }

    /// <summary>True on Azure App Service (Windows): the site's name and its persistent %HOME% are set.</summary>
    public static bool OnAppService =>
        Environment.GetEnvironmentVariable("WEBSITE_SITE_NAME") is { Length: > 0 } && Environment.GetEnvironmentVariable("HOME") is { Length: > 0 };

    /// <summary>
    /// Defaults of the hosted game, below every other source (appsettings*.json, the environment, the command line override them).
    /// On App Service: the data folder on the persistent share (<c>%HOME%\data\PartyElephantOnline</c>: settings, autosave, the store's
    /// snapshot, the voice clip cache), the live <c>players.db</c> on the instance's local disk (<c>%TEMP%\PartyElephantOnline</c>, i.e.
    /// <c>D:\local\Temp</c>), the browser's address from <c>X-Client-IP</c>. Elsewhere (a developer's run): <c>online-data</c> beside the app.
    /// </summary>
    internal static Dictionary<string, string?> OnlineDefaults(string contentRoot, string pathBase)
    {
        bool azure = OnAppService;
        var data = azure ? Path.Combine(Environment.GetEnvironmentVariable("HOME")!, "data", "PartyElephantOnline") : Path.Combine(contentRoot, "online-data");
        return new()
        {
            ["Online:DataDir"] = data,
            ["Online:StoreDir"] = azure ? Path.Combine(Path.GetTempPath(), "PartyElephantOnline") : null,
            ["Online:PathBase"] = pathBase,               // the sign-in cookie's path
            ["Online:ClientIpHeader"] = azure ? "X-Client-IP" : null,
            ["Hosts:CacheMaxMb"] = "1024",                // the clip cache shares the plan's %HOME% quota
        };
    }

    /// <summary>Normalizes <c>Online:Mode</c> (anything but <c>local</c> is <c>tunnel</c>, today's behaviour).</summary>
    public static string ModeOf(IConfiguration config) =>
        string.Equals(config["Online:Mode"]?.Trim(), LocalMode, StringComparison.OrdinalIgnoreCase) ? LocalMode : TunnelMode;

    public static WebApplication Build(string[] args, Action<WebApplicationBuilder>? configure = null)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { Args = args });
        // Deploy-time secrets (Cloud:HostKey, Tunnel:Key, Cookie:Key, Host:Key ...) and Online:Mode live next to the app, never in
        // the repo or in site-wide app settings.
        builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true, reloadOnChange: false);
        configure?.Invoke(builder);
        var webRoot = FindWebRoot(builder.Environment.ContentRootPath);
        var modelsRoot = FindModelsRoot(webRoot, builder.Environment.ContentRootPath);
        // glb geometry shrinks by about a third with brotli; the jpg textures are not worth it (only the glb type is listed)
        builder.Services.AddResponseCompression(o =>
        {
            o.EnableForHttps = true;
            o.MimeTypes = ["model/gltf-binary"];
            o.Providers.Add<BrotliCompressionProvider>();
            o.Providers.Add<GzipCompressionProvider>();
        });
        builder.Services.Configure<BrotliCompressionProviderOptions>(o => o.Level = CompressionLevel.Fastest);
        builder.Services.Configure<GzipCompressionProviderOptions>(o => o.Level = CompressionLevel.Fastest);

        var options = new CloudOptions();
        builder.Configuration.GetSection("Cloud").Bind(options);
        if (builder.Configuration["PE_HOST_KEY"] is { Length: > 0 } hostKey) options.HostKey = hostKey;
        if (builder.Configuration["PE_ICE_SERVERS"] is { Length: > 0 } ice)
            options.IceServers = ice.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (builder.Configuration["PE_PATH_BASE"] is { } pb) options.PathBase = pb;
        options.OnlineMode = ModeOf(builder.Configuration);
        bool local = options.OnlineMode == LocalMode;

        builder.Services.AddSingleton(options);
        builder.Services.AddSingleton<RoomRegistry>();
        // Party Elephant Online in tunnel mode: the tunnel listener and the forwarding of /online, /api/online and /admin
        // (Tunnel/TunnelFront.cs). In local mode the front stays for /_tunnel/status (the hostLag monitor) but forwards nothing.
        builder.AddTunnelFront(forwardOnline: !local);
        builder.Services.AddIntranetBridge(builder.Configuration);   // intranet bridge (Bridge/, docs/INTRANET_BRIDGE.md)
        if (local)
        {
            builder.Configuration.Sources.Insert(0, new Microsoft.Extensions.Configuration.Memory.MemoryConfigurationSource
            { InitialData = OnlineDefaults(builder.Environment.ContentRootPath, options.PathBase) });
            // the "directory" and "tts" clients come from the bridge (no keys here: its aiservices end adds them)
            builder.Services.AddOnlineGame(builder.Configuration, builder.Environment, directIntranet: false);
        }
        else
        {
            // back in tunnel mode after local mode: the last minute of the local store reaches the share (the process may
            // have been killed before its last snapshot), so a rollback to aiservices can import it (docs: cutover)
            builder.Services.AddHostedService(sp => new LeftoverStoreFlush(builder.Configuration, builder.Environment.ContentRootPath, options.PathBase,
                sp.GetRequiredService<ILoggerFactory>().CreateLogger("PartyElephant.Online.Store")));
        }
        builder.Services.Configure<ForwardedHeadersOptions>(o =>
        {
            o.ForwardedHeaders = ForwardedHeaders.XForwardedProto;
            o.KnownIPNetworks.Clear();
            o.KnownProxies.Clear();
        });

        var app = builder.Build();
        app.UseForwardedHeaders();
        if (!string.IsNullOrEmpty(options.PathBase)) app.UsePathBase(options.PathBase);
        app.Use(async (ctx, next) =>
        {
            // /PartyElephant → /PartyElephant/ so the page's relative URLs resolve under the app path.
            if (ctx.Request.Path == "" && ctx.Request.PathBase.HasValue)
            {
                ctx.Response.Redirect(ctx.Request.PathBase + "/" + ctx.Request.QueryString);
                return;
            }
            ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
            ctx.Response.Headers["Referrer-Policy"] = "no-referrer";
            await next();
        });
        // 20 s keepalive on every socket (the game's /online/ws accepts with the middleware's default): well inside
        // httpPlatformHandler's requestTimeout (web.config) and the App Service front end's idle limit
        app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TunnelFront.KeepAlive });
        // Before the compression, the static files and the local endpoints: forwarded responses go out as the online service sent them.
        app.UseTunnelFront();
        app.UseIntranetBridge();   // the bridge link endpoints (no-op unless configured)
        app.MapProbe();   // the network probe at /_probe/ (Probe.cs; docs/AZURE_NETWORK_MEASUREMENTS.md)
        if (local) app.MapOnlineGame();
        app.UseResponseCompression();

        // Model textures carry a content hash in their names (textures/lib/paint_d_f3e63bae.jpg, lib_512/ the same at half size): cached for good. Everything else revalidates (ETag).
        static void CacheHeaders(StaticFileResponseContext c) =>
            c.Context.Response.Headers.CacheControl = c.Context.Request.Path.StartsWithSegments("/models") && c.Context.Request.Path.Value!.Contains("/textures/lib")
                ? "public, max-age=31536000, immutable" : "no-cache";

        if (webRoot is not null)
        {
            var files = new PhysicalFileProvider(webRoot);
            var types = new FileExtensionContentTypeProvider();
            types.Mappings[".webmanifest"] = "application/manifest+json";
            types.Mappings[".mjs"] = "text/javascript";
            types.Mappings[".glb"] = "model/gltf-binary";
            types.Mappings[".opus"] = "audio/ogg";
            types.Mappings[".webp"] = "image/webp";
            types.Mappings[".avif"] = "image/avif";
            types.Mappings[".woff2"] = "font/woff2";
            app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = files });
            app.UseStaticFiles(new StaticFileOptions
            {
                FileProvider = files,
                ContentTypeProvider = types,
                // The page changes with every deploy; let the browser revalidate (ETag) instead of caching blindly.
                OnPrepareResponse = CacheHeaders,
            });
            if (modelsRoot is not null)
            {
                app.UseStaticFiles(new StaticFileOptions
                {
                    RequestPath = "/models",
                    FileProvider = new PhysicalFileProvider(modelsRoot),
                    ContentTypeProvider = types,
                    OnPrepareResponse = CacheHeaders,
                });
                // the avatars drawn in the phone's karts on High quality (published inside play/models/characters; from the source tree: game/assets/characters)
                var chars = Path.Combine(Path.GetDirectoryName(modelsRoot)!, "characters");
                if (Directory.Exists(chars))
                    app.UseStaticFiles(new StaticFileOptions
                    {
                        RequestPath = "/models/characters",
                        FileProvider = new PhysicalFileProvider(chars),
                        ContentTypeProvider = new FileExtensionContentTypeProvider(new Dictionary<string, string> { [".glb"] = "model/gltf-binary" }),
                        OnPrepareResponse = CacheHeaders,
                    });
            }
        }

        app.MapPartyElephantApi();
        // Placeholder only while there is no phone page: routing runs before the static files, so an endpoint for "/" would
        // shadow index.html (UseDefaultFiles' rewrite comes too late once an endpoint has been picked).
        if (webRoot is null || !File.Exists(Path.Combine(webRoot, "index.html")))
            app.MapGet("/", () => Results.Content(
                "<!doctype html><meta charset=utf-8><title>Party Elephant</title><p>Party Elephant: the phone page is not deployed yet.",
                "text/html; charset=utf-8"));

        app.Logger.LogInformation("web root: {WebRoot}; online: {Mode}", webRoot ?? "(none)", options.OnlineMode);
        return app;
    }

    /// <summary>Tunnel mode: snapshots a local store left behind by local mode when it is newer than the share's copy.</summary>
    private sealed class LeftoverStoreFlush(IConfiguration config, string contentRoot, string pathBase, ILogger log) : IHostedService
    {
        public Task StartAsync(CancellationToken ct)
        {
            try
            {
                var o = new OnlineOptions();
                new ConfigurationBuilder().Add(new Microsoft.Extensions.Configuration.Memory.MemoryConfigurationSource { InitialData = OnlineDefaults(contentRoot, pathBase) })
                    .AddConfiguration(config).Build().GetSection(OnlineOptions.Section).Bind(o);
                if (!o.SnapshotsStore) return Task.CompletedTask;
                var live = Path.Combine(o.ResolveStoreDir(), "players.db");
                var snap = Path.Combine(o.ResolveDataDir(), "players.db");
                if (!File.Exists(live)) return Task.CompletedTask;
                static DateTime Newest(string p) => new[] { p, p + "-wal" }.Where(File.Exists).Select(File.GetLastWriteTimeUtc).DefaultIfEmpty(DateTime.MinValue).Max();
                if (File.Exists(snap) && File.GetLastWriteTimeUtc(snap) >= Newest(live)) return Task.CompletedTask;
                PartyElephant.Online.Store.StoreSnapshots.WriteSnapshot(live, snap);
                log.LogWarning("player store: the local store left by local mode was snapshotted to {Snapshot}", snap);
            }
            catch (Exception ex) { log.LogWarning("player store: the leftover local store could not be snapshotted: {Message}", ex.Message); }
            return Task.CompletedTask;
        }

        public Task StopAsync(CancellationToken ct) => Task.CompletedTask;
    }
}
