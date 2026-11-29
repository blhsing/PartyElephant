using Microsoft.Extensions.DependencyInjection.Extensions;
using PartyElephant.Core;
using PartyElephant.Net.Contracts;
using PartyElephant.Server.Contracts;
using PartyElephant.Server.Display;
using PartyElephant.Server.Game;
using PartyElephant.Server.Hosting;
using PartyElephant.Server.Persistence;

// PartyElephant.Server — authoritative laptop server.
//   dotnet run --project src/PartyElephant.Server -- --dev --bots 12 --no-network
// Options: --dev, --bots N, --data <dir>, --no-network, --fresh, --display-port N, --dev-port N, --web <dir>

// Elevated network setup child (`--pe-net-setup …`): must run before anything else starts.
if (PartyElephant.Net.Setup.NetworkSetupCli.TryRun(args) is int setupExit) Environment.Exit(setupExit);

var options = ServerOptions.Parse(args);
var data = new DataStore(options.DataDir);

var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = [], // our own flags are parsed above; keep them away from the configuration binder
    ContentRootPath = AppContext.BaseDirectory,
});
builder.Logging.AddProvider(new FileLoggerProvider(data.LogsDir));
builder.Logging.AddFilter("Microsoft.AspNetCore", LogLevel.Warning);

var modules = ServerModules.Discover(options);

// Never wait long for open requests on exit (sockets are closed at ApplicationStopping anyway).
builder.WebHost.UseShutdownTimeout(TimeSpan.FromSeconds(3));
builder.WebHost.ConfigureKestrel(k =>
{
    k.ListenLocalhost(options.DisplayPort);
    foreach (var m in modules) m.ConfigureKestrel(k, options);
});

var services = builder.Services;
services.AddSingleton(options);
services.AddSingleton(data);
services.AddSingleton<PhotoStore>();
services.AddSingleton<GameHost>();
services.AddSingleton<IPhoneLinkSink>(sp => sp.GetRequiredService<GameHost>());
services.AddHostedService(sp => sp.GetRequiredService<GameHost>());
foreach (var m in modules) m.ConfigureServices(builder, options);
if (options.NoNetwork) services.Replace(ServiceDescriptor.Singleton<INetworkControl, NullNetworkControl>());
else services.TryAddSingleton<INetworkControl, NullNetworkControl>();

var app = builder.Build();
app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(15) });
foreach (var m in modules) m.Configure(app, options);
DisplayEndpoints.Map(app, options);

app.Logger.LogInformation("Party Elephant server: display ws://127.0.0.1:{Port}/display, data {Data}, modules [{Modules}], minigames [{Games}]",
    options.DisplayPort, data.Root, string.Join(", ", modules.Select(m => m.GetType().Name)),
    string.Join(", ", PartyElephant.Core.Contracts.MinigameRegistry.Ids));
if (app.Services.GetRequiredService<INetworkControl>() is NullNetworkControl)
    app.Logger.LogInformation("Network control: none (hotspot not managed)");

app.Run();

/// <summary>Exposed for WebApplicationFactory-style tests.</summary>
public partial class Program;
