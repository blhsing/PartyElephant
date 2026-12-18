using System.Text.Json.Serialization;
using System.Text.Json;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;
using PartyElephant.Online.Admin;
using PartyElephant.Online.Api;
using PartyElephant.Online.Auth;
using PartyElephant.Online.Hosting;
using PartyElephant.Online.Store;
using PartyElephant.Online.Transport;
using Tmc.InternetTunnel;

namespace PartyElephant.Online;

/// <summary>Admin health line "tunnel": disabled without Internet:FrontUrl/Key, else ok while a tunnel connection is open.</summary>
public sealed class TunnelHealthProbe(TunnelOptions options) : IOnlineHealthProbe
{
    public string Name => "tunnel";
    public Task<HealthCheck> CheckAsync(CancellationToken ct) => Task.FromResult(
        !options.Enabled ? HealthCheck.Disabled("Internet:FrontUrl / Internet:Key not set")
        : TunnelListener.Live > 0 ? HealthCheck.Ok(detail: $"{TunnelListener.Live} of {Math.Max(1, options.Connections)} connections ({TunnelListener.Transports})"
            + (TunnelListener.LiveHttp > 0 ? "; " + HttpTunnelStats.Summary() : ""))
        : HealthCheck.Down(TunnelListener.LastError ?? "connecting"));
}

/// <summary>
/// The online game as a library (<see cref="AddOnlineGame"/> + <see cref="MapOnlineGame"/>), hosted either
/// <list type="bullet">
/// <item>by the Windows service on aiservices (<see cref="Build"/>, this project's Program.cs: the fallback host), or</item>
/// <item>inside the Azure app PartyElephant.Cloud when its <c>Online:Mode</c> is <c>local</c> (docs/AZURE_GAME_SERVER_PLAN.md).</item>
/// </list>
/// The standalone service (docs/ONLINE_CONTRACT.md): Kestrel on 127.0.0.1:18130 under the path base <c>/PartyElephant</c>, as a
/// Windows service when started by the service manager. Configuration: appsettings.json, <c>secrets.json</c> in the data folder
/// (<see cref="OnlineOptions.DataDir"/>), user secrets (Development), environment variables with the prefix <c>PEONLINE_</c>, then
/// the command line (<c>--Online:DataDir=...</c>). Tests call <see cref="Build"/> with their own settings and services.
/// </summary>
public static class OnlineApp
{
    /// <summary>
    /// The game's services: options (section <c>Online</c>), the data folder and the player store (restored or imported first,
    /// snapshotted when kept apart: <see cref="StoreSnapshots"/>), sign-in, the hosts, the 60 Hz <see cref="OnlineGameHost"/> and the
    /// socket. Intranet calls use the named clients <c>"directory"</c> and <c>"tts"</c>: with <paramref name="directIntranet"/> they are
    /// direct connections (aiservices); without, the host configures them (Azure: the intranet bridge's <c>AddIntranetBridge</c>,
    /// called before this). Response compression and the static phone page are the host's.
    /// </summary>
    public static IServiceCollection AddOnlineGame(this IServiceCollection services, IConfiguration config, IHostEnvironment env, bool directIntranet)
    {
        services.Configure<OnlineOptions>(config.GetSection(OnlineOptions.Section));
        services.TryAddSingleton(TimeProvider.System);
        services.AddHttpClient();
        if (directIntranet)
        {
            // on the internal network: always direct, never through the machine's proxy settings
            services.AddHttpClient(DirectoryClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { UseProxy = false });
            services.AddHttpClient(PartyElephant.Online.Hosts.HostsOptions.TtsHttpClientName).ConfigurePrimaryHttpMessageHandler(() =>
                new SocketsHttpHandler { UseProxy = false, PooledConnectionLifetime = TimeSpan.FromMinutes(5) });
            // the model gateway (gift prices): direct on the intranet, never through the machine's proxy
            services.AddHttpClient(Api.GatewayGiftPrice.HttpClientName).ConfigurePrimaryHttpMessageHandler(() =>
                new SocketsHttpHandler { UseProxy = false, PooledConnectionLifetime = TimeSpan.FromMinutes(5) });
        }
        services.AddSingleton(sp =>
        {
            var o = sp.GetRequiredService<IOptions<OnlineOptions>>().Value;
            return new OnlineDataStore(o.ResolveDataDir(), o.SnapshotsStore ? o.ResolveStoreDir() : null);
        });
        services.AddSingleton(sp =>
        {
            var data = sp.GetRequiredService<OnlineDataStore>();
            // an import waiting in {data}\import, or the snapshot when the local copy is gone (a site restart or a new instance)
            if (StoreSnapshots.Prepare(data, sp.GetRequiredService<IOptions<OnlineOptions>>().Value.SnapshotsStore) is { } did)
                sp.GetRequiredService<ILoggerFactory>().CreateLogger("PartyElephant.Online.Store").LogWarning("player store: {Did}", did);
            return new PlayerStore(data.DatabasePath);
        });
        // before the game host: hosted services stop in reverse order, so the last snapshot follows the game's last writes
        services.AddSingleton<StoreSnapshots>();
        services.AddHostedService(sp => sp.GetRequiredService<StoreSnapshots>());
        services.AddSingleton<IOnlineHealthProbe>(sp => sp.GetRequiredService<StoreSnapshots>());
        if (DevDirectory.From(config, env) is { } dev) services.TryAddSingleton<IDirectoryClient>(dev);
        services.TryAddSingleton<IDirectoryClient, DirectoryClient>();
        services.AddSingleton<Api.GatewayGiftPrice>();
        services.AddSingleton<TmcAuth>();
        services.AddSingleton<SignInThrottle>();
        // the online hosts (Hosts/ project); Hosts:Enabled=false runs without them (tests)
        if (!string.Equals(config["Hosts:Enabled"], "false", StringComparison.OrdinalIgnoreCase))
        {
            services.TryAddSingleton<PartyElephant.Online.Hosts.IOnlineHosts>(sp => new PartyElephant.Online.Hosts.OnlineHosts(
                PartyElephant.Online.Hosts.HostsOptions.From(k => sp.GetRequiredService<IConfiguration>()[k],
                    sp.GetRequiredService<IOptions<OnlineOptions>>().Value.ResolveDataDir()),
                history: sp.GetRequiredService<PlayerStore>(),
                log: m => sp.GetRequiredService<ILoggerFactory>().CreateLogger("PartyElephant.Online.Hosts").LogWarning("{Message}", m),
                speechHttp: sp.GetRequiredService<IHttpClientFactory>().CreateClient(PartyElephant.Online.Hosts.HostsOptions.TtsHttpClientName)));
            services.TryAddSingleton<IHostsBridge>(sp => new OnlineHostsBridge(sp.GetRequiredService<PartyElephant.Online.Hosts.IOnlineHosts>()));
        }
        services.TryAddSingleton<IHostsBridge, NullHostsBridge>();
        services.AddSingleton<OnlineGameHost>();
        services.AddHostedService(sp => sp.GetRequiredService<OnlineGameHost>());
        services.AddSingleton<OnlineSocket>();
        services.ConfigureHttpJsonOptions(o =>
        {
            o.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
        });
        // the online landscape views (Glide, Trapdoor) send the whole scene to phones and the TV view; off in the party laptop build
        PartyElephant.Core.Minigames.GlideAcademy.PhoneViewEnabled = true;
        PartyElephant.Core.Minigames.TrapdoorTwirl.DefaultPhoneViews = true;
        PartyElephant.Core.Minigames.BumperBash.DefaultPhoneViews = true;
        return services;
    }

    /// <summary>
    /// The game's middleware and endpoints, relative to the path base the host already applied (after UsePathBase and UseWebSockets,
    /// before the host's static files): the CSRF guard of <c>/api/online</c>, <c>/online/ws</c>, the API, the admin API and UI at
    /// <c>/admin/</c>, <c>/api/online/health</c> and <c>/api/online/loop</c>. The host keeps its own <c>/api/health</c>.
    /// </summary>
    public static WebApplication MapOnlineGame(this WebApplication app)
    {
        var options = app.Services.GetRequiredService<IOptions<OnlineOptions>>().Value;
        // CSRF guard: every non-GET API call carries X-PE: 1 (the laptop's host API is authenticated by its key instead)
        app.Use(async (ctx, next) =>
        {
            var p = ctx.Request.Path;
            if (p.StartsWithSegments("/api/online") && !p.StartsWithSegments("/api/online/host")
                && !HttpMethods.IsGet(ctx.Request.Method) && !HttpMethods.IsHead(ctx.Request.Method) && !HttpMethods.IsOptions(ctx.Request.Method)
                && ctx.Request.Headers["X-PE"] != "1")
            {
                ctx.Response.StatusCode = 400;
                await ctx.Response.WriteAsJsonAsync(new { ok = false, error = "missingHeader" });
                return;
            }
            if (p.StartsWithSegments("/api/online")) ctx.Response.Headers.CacheControl = "no-store";
            if (p.Value == "/admin") { ctx.Response.Redirect(ctx.Request.PathBase + "/admin/"); return; }
            await next();
        });

        app.Map("/online/ws", (HttpContext ctx, OnlineSocket socket) => socket.HandleAsync(ctx));
        OnlineApi.Map(app);
        AdminApi.Map(app);
        app.MapGet("/api/online/health", () => Results.Ok(new { ok = true }));
        // the game loop's cost (no player data): idle or ticking, ticks and wake-ups per second, the loop thread's CPU; and the process's
        app.MapGet("/api/online/loop", (OnlineGameHost host) =>
        {
            using var proc = System.Diagnostics.Process.GetCurrentProcess();
            return Results.Ok(new
            {
                loop = host.LoopStats, connections = host.ConnectionCount, tvViewers = host.TvViewerCount, tickCount = host.TickCount,
                processCpuSeconds = Math.Round(proc.TotalProcessorTime.TotalSeconds, 2), workingSetMB = proc.WorkingSet64 / (1024 * 1024),
                managedMB = GC.GetTotalMemory(false) / (1024 * 1024), gc = new[] { GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2) },
                allocatedMB = GC.GetTotalAllocatedBytes(false) / (1024 * 1024), serverGc = System.Runtime.GCSettings.IsServerGC,
                gcLatency = System.Runtime.GCSettings.LatencyMode.ToString(),
            });
        });

        if (options.ResolveAdminRoot() is { } adminRoot)
        {
            var files = new PhysicalFileProvider(adminRoot);
            app.UseDefaultFiles(new DefaultFilesOptions { RequestPath = "/admin", FileProvider = files });
            app.UseStaticFiles(new StaticFileOptions
            {
                RequestPath = "/admin", FileProvider = files, ContentTypeProvider = ContentTypes(),
                OnPrepareResponse = c => c.Context.Response.Headers.CacheControl = "no-cache",
            });
        }
        else app.Logger.LogWarning("wwwroot-admin not found: the admin UI is not served");
        return app;
    }

    private static FileExtensionContentTypeProvider ContentTypes()
    {
        var types = new FileExtensionContentTypeProvider();
        types.Mappings[".glb"] = "model/gltf-binary";
        types.Mappings[".ktx2"] = "image/ktx2";
        types.Mappings[".ogg"] = "audio/ogg";
        types.Mappings[".webmanifest"] = "application/manifest+json";
        return types;
    }

    /// <summary>The standalone service (the Windows service on aiservices; the tests).</summary>
    public static WebApplication Build(string[] args, Action<WebApplicationBuilder>? configure = null)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = args,
            ContentRootPath = AppContext.BaseDirectory,
        });
        builder.Host.UseWindowsService(o => o.ServiceName = "PartyElephantOnline");
        // the service's settings file is appsettings.Online.json, not appsettings.json: PartyElephant.Cloud references this project, and
        // a second appsettings.json would collide with the Cloud's own in its output (NETSDK1152)
        var all = builder.Configuration.Sources;
        int first = all.Select((s, i) => (s, i)).FirstOrDefault(x => x.s is Microsoft.Extensions.Configuration.Json.JsonConfigurationSource j
            && string.Equals(j.Path, "appsettings.json", StringComparison.OrdinalIgnoreCase), (null!, -1)).i;
        all.Insert(first + 1, new ConfigurationBuilder().SetBasePath(builder.Environment.ContentRootPath)
            .AddJsonFile("appsettings.Online.json", optional: true, reloadOnChange: false).Sources[0]);
        builder.Configuration.AddEnvironmentVariables("PEONLINE_");
        builder.Configuration.AddCommandLine(args);
        configure?.Invoke(builder);

        // secrets.json in the data folder (contract names: Directory:Key, Cookie:Key, Host:Key, Tts:Key, Internet:Key, Writer:*);
        // the environment, user secrets and the command line still override it
        var dataDir = builder.Configuration[$"{OnlineOptions.Section}:DataDir"] ?? OnlineOptions.DefaultDataDir;
        var secrets = Path.Combine(Path.GetFullPath(dataDir), "secrets.json");
        var sources = builder.Configuration.Sources;
        // after appsettings*.json, so user secrets, the environment and the command line override it
        int at = sources.Select((s, i) => (s, i)).LastOrDefault(x => x.s is Microsoft.Extensions.Configuration.Json.JsonConfigurationSource j
            && j.Path?.StartsWith("appsettings", StringComparison.OrdinalIgnoreCase) == true).i + 1;
        var tmp = new ConfigurationBuilder().AddJsonFile(secrets, optional: true, reloadOnChange: false).Sources[0];
        sources.Insert(Math.Min(at, sources.Count), tmp);

        // Online:Mode=bridge: aiservices after the game moved to Azure. The intranet bridge agent and the TV relay only; no game
        // loop, no sign-in, no player API, no admin (Bridge/BridgeAgent.cs, docs/INTRANET_BRIDGE.md).
        if (Bridge.BridgeAgent.IsBridgeMode(builder.Configuration)) return Bridge.BridgeAgent.Build(builder);

        var services = builder.Services;
        // Online:Game=off (after the cutover to Azure): the process stays up for the tunnel and the intranet bridge's aiservices
        // end, without the game loop, the store, the API, the phone page and the admin
        if (GameEnabled(builder.Configuration)) services.AddOnlineGame(builder.Configuration, builder.Environment, directIntranet: true);
        else services.Configure<OnlineOptions>(builder.Configuration.GetSection(OnlineOptions.Section));
        services.AddResponseCompression(o =>
        {
            o.MimeTypes = ResponseCompressionDefaults.MimeTypes.Concat(["model/gltf-binary"]);
            o.Providers.Add<BrotliCompressionProvider>();
            o.Providers.Add<GzipCompressionProvider>();
        });

        var url = builder.Configuration[$"{OnlineOptions.Section}:Url"] ?? new OnlineOptions().Url;
        builder.WebHost.UseUrls(url);
        // each browser WebSocket through the internet tunnel is one HTTP/2 stream on a tunnel connection (default limit 100)
        builder.WebHost.ConfigureKestrel(k => k.Limits.Http2.MaxStreamsPerConnection = 1000);
        // the internet entry: this process keeps tunnel connections open to the Azure front (Internet:FrontUrl, Internet:Key, Internet:Proxy)
        builder.AddInternetTunnel();
        services.AddSingleton<IOnlineHealthProbe, TunnelHealthProbe>();

        var app = builder.Build();
        Configure(app);
        return app;
    }

    private static void Configure(WebApplication app)
    {
        var options = app.Services.GetRequiredService<IOptions<OnlineOptions>>().Value;
        app.UseInternetTunnelOrigin();
        if (!string.IsNullOrEmpty(options.PathBase)) app.UsePathBase(options.PathBase);
        app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(20) });
        app.UseResponseCompression();
        bool game = GameEnabled(app.Configuration);
        // the installer's and IIS front's check (deploy/online)
        app.MapGet("/api/health", () => Results.Ok(new { ok = true, game = game ? "on" : "off" }));
        if (!game) { app.Logger.LogWarning("Online:Game=off: the game is not hosted here"); return; }
        app.MapOnlineGame();
        ServeStatic(app, options);
    }

    /// <summary><c>Online:Game</c>: anything but <c>off</c> hosts the game (the standalone service's default).</summary>
    public static bool GameEnabled(IConfiguration config) =>
        !string.Equals(config[$"{OnlineOptions.Section}:Game"]?.Trim(), "off", StringComparison.OrdinalIgnoreCase);

    /// <summary>The phone page (web/play) at the root and the phone 3D views' models at /models/ (the admin UI: <see cref="MapOnlineGame"/>).</summary>
    internal static void ServeStatic(WebApplication app, OnlineOptions options, bool admin = false)
    {
        var types = ContentTypes();
        if (options.ResolveModelsRoot() is { } modelsRoot)
        {
            app.UseStaticFiles(new StaticFileOptions
            {
                RequestPath = "/models", FileProvider = new PhysicalFileProvider(modelsRoot), ContentTypeProvider = types,
                OnPrepareResponse = c => c.Context.Response.Headers.CacheControl =
                    c.Context.Request.Path.Value!.Contains("/textures/lib") ? "public, max-age=31536000, immutable" : "no-cache",
            });
            var chars = Path.Combine(Path.GetDirectoryName(modelsRoot)!, "characters");
            if (Directory.Exists(chars))
                app.UseStaticFiles(new StaticFileOptions
                {
                    RequestPath = "/models/characters", FileProvider = new PhysicalFileProvider(chars),
                    ContentTypeProvider = new FileExtensionContentTypeProvider(new Dictionary<string, string> { [".glb"] = "model/gltf-binary" }),
                    OnPrepareResponse = c => c.Context.Response.Headers.CacheControl = "no-cache",
                });
        }
        if (options.ResolveWebRoot() is { } webRoot)
        {
            // online mode: the page sees no ?room= and finds /api/online/config
            var files = new PhysicalFileProvider(webRoot);
            app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = files });
            app.UseStaticFiles(new StaticFileOptions
            {
                FileProvider = files, ContentTypeProvider = types,
                OnPrepareResponse = c => c.Context.Response.Headers.CacheControl = "no-cache",
            });
        }
        else app.Logger.LogWarning("web/play not found: the phone page is not served");
    }
}
