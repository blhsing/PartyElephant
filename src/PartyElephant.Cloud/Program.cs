using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.FileProviders;
using PartyElephant.Cloud;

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

var builder = WebApplication.CreateBuilder(new WebApplicationOptions { Args = args });
var webRoot = FindWebRoot(builder.Environment.ContentRootPath);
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
        OnPrepareResponse = c => c.Context.Response.Headers.CacheControl = "no-cache",
    });
}

app.MapPartyElephantApi();
// Placeholder only while there is no phone page: routing runs before the static files, so an endpoint for "/" would
// shadow index.html (UseDefaultFiles' rewrite comes too late once an endpoint has been picked).
if (webRoot is null || !File.Exists(Path.Combine(webRoot, "index.html")))
    app.MapGet("/", () => Results.Content(
        "<!doctype html><meta charset=utf-8><title>Party Elephant</title><p>Party Elephant: the phone page is not deployed yet.",
        "text/html; charset=utf-8"));

app.Logger.LogInformation("web root: {WebRoot}", webRoot ?? "(none)");
app.Run();
