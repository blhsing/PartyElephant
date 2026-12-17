using System.IO.Compression;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.FileProviders;
using PartyElephant.Cloud;
using PartyElephant.Cloud.Bridge;
using PartyElephant.Cloud.Tunnel;

// The phone page (web/play) is copied into "play" of the build/publish output. When run from the source tree
// (dotnet run), fall back to the repo's web/play so edits show up without a rebuild.
static string? FindWebRoot(string contentRoot)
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
static string? FindModelsRoot(string? webRoot, string contentRoot)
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

var builder = WebApplication.CreateBuilder(new WebApplicationOptions { Args = args });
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
// Deploy-time secrets (e.g. Cloud:HostKey) live next to the app, never in the repo or in site-wide app settings.
builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true, reloadOnChange: false);

var options = new CloudOptions();
builder.Configuration.GetSection("Cloud").Bind(options);
if (builder.Configuration["PE_HOST_KEY"] is { Length: > 0 } hostKey) options.HostKey = hostKey;
if (builder.Configuration["PE_ICE_SERVERS"] is { Length: > 0 } ice)
    options.IceServers = ice.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
if (builder.Configuration["PE_PATH_BASE"] is { } pb) options.PathBase = pb;

builder.Services.AddSingleton(options);
builder.Services.AddSingleton<RoomRegistry>();
// Party Elephant Online: the tunnel listener and the forwarding of /online, /api/online and /admin (Tunnel/TunnelFront.cs).
builder.AddTunnelFront();
// intranet bridge: the link from aiservices, the "directory" and "tts" clients over it, the TV relay's feed (Bridge/, docs/INTRANET_BRIDGE.md)
builder.Services.AddIntranetBridge(builder.Configuration);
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
app.UseWebSockets();
// Before the compression, the static files and the local endpoints: forwarded responses go out as the online service sent them.
app.UseTunnelFront();
app.UseIntranetBridge();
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
app.MapProbe();   // the network probe at /_probe/ (Probe.cs; docs/AZURE_NETWORK_MEASUREMENTS.md)
// Placeholder only while there is no phone page: routing runs before the static files, so an endpoint for "/" would
// shadow index.html (UseDefaultFiles' rewrite comes too late once an endpoint has been picked).
if (webRoot is null || !File.Exists(Path.Combine(webRoot, "index.html")))
    app.MapGet("/", () => Results.Content(
        "<!doctype html><meta charset=utf-8><title>Party Elephant</title><p>Party Elephant: the phone page is not deployed yet.",
        "text/html; charset=utf-8"));

app.Logger.LogInformation("web root: {WebRoot}", webRoot ?? "(none)");
app.Run();
