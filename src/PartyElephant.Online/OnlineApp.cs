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
/// Builds the online service (docs/ONLINE_CONTRACT.md): Kestrel on 127.0.0.1:18130 under the path base <c>/PartyElephant</c>, as a
/// Windows service when started by the service manager. Configuration: appsettings.json, <c>secrets.json</c> in the data folder
/// (<see cref="OnlineOptions.DataDir"/>), user secrets (Development), environment variables with the prefix <c>PEONLINE_</c>, then
/// the command line (<c>--Online:DataDir=...</c>). Tests call <see cref="Build"/> with their own settings and services.
/// </summary>
public static class OnlineApp
{
    public static WebApplication Build(string[] args, Action<WebApplicationBuilder>? configure = null)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = args,
            ContentRootPath = AppContext.BaseDirectory,
        });
        builder.Host.UseWindowsService(o => o.ServiceName = "PartyElephantOnline");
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
        services.Configure<OnlineOptions>(builder.Configuration.GetSection(OnlineOptions.Section));
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(sp => new OnlineDataStore(sp.GetRequiredService<IOptions<OnlineOptions>>().Value.ResolveDataDir()));
        services.AddSingleton(sp => new PlayerStore(sp.GetRequiredService<OnlineDataStore>().DatabasePath));
        if (DevDirectory.From(builder.Configuration, builder.Environment) is { } dev) services.TryAddSingleton<IDirectoryClient>(dev);
        services.TryAddSingleton<IDirectoryClient, DirectoryClient>();
        services.AddSingleton<TmcAuth>();
        services.AddSingleton<SignInThrottle>();
        // the online hosts (Hosts/ project); Hosts:Enabled=false runs without them (tests)
        if (!string.Equals(builder.Configuration["Hosts:Enabled"], "false", StringComparison.OrdinalIgnoreCase))
        {
            services.TryAddSingleton<PartyElephant.Online.Hosts.IOnlineHosts>(sp => new PartyElephant.Online.Hosts.OnlineHosts(
                PartyElephant.Online.Hosts.HostsOptions.From(k => sp.GetRequiredService<IConfiguration>()[k],
                    sp.GetRequiredService<IOptions<OnlineOptions>>().Value.ResolveDataDir()),
                history: sp.GetRequiredService<PlayerStore>(),
                log: m => sp.GetRequiredService<ILoggerFactory>().CreateLogger("PartyElephant.Online.Hosts").LogWarning("{Message}", m)));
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
        // the online landscape views (Glide, Trapdoor) send the whole scene to phones and the TV view; off in the party laptop build
        PartyElephant.Core.Minigames.GlideAcademy.PhoneViewEnabled = true;
        PartyElephant.Core.Minigames.TrapdoorTwirl.DefaultPhoneViews = true;
        PartyElephant.Core.Minigames.BumperBash.DefaultPhoneViews = true;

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
        app.MapGet("/api/health", () => Results.Ok(new { ok = true }));   // the installer's and IIS front's check (deploy/online)

        app.UseResponseCompression();
        ServeStatic(app, options);
    }

    /// <summary>The phone page (web/play) at the root, the phone 3D views' models at /models/, the admin UI at /admin/ (not in
    /// the bridge agent's TV relay: <paramref name="admin"/> false).</summary>
    internal static void ServeStatic(WebApplication app, OnlineOptions options, bool admin = true)
    {
        var types = new FileExtensionContentTypeProvider();
        types.Mappings[".glb"] = "model/gltf-binary";
        types.Mappings[".ktx2"] = "image/ktx2";
        types.Mappings[".ogg"] = "audio/ogg";
        types.Mappings[".webmanifest"] = "application/manifest+json";

        if (admin && options.ResolveAdminRoot() is { } adminRoot)
        {
            var files = new PhysicalFileProvider(adminRoot);
            app.UseDefaultFiles(new DefaultFilesOptions { RequestPath = "/admin", FileProvider = files });
            app.UseStaticFiles(new StaticFileOptions
            {
                RequestPath = "/admin", FileProvider = files, ContentTypeProvider = types,
                OnPrepareResponse = c => c.Context.Response.Headers.CacheControl = "no-cache",
            });
        }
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
