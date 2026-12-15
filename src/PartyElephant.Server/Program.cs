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
// Options: --dev, --bots N, --data <dir>, --no-network, --fresh, --display-port N, --dev-port N, --web <dir>, --pop-itemtest

// Elevated network setup child (`--pe-net-setup …`): must run before anything else starts.
if (PartyElephant.Net.Setup.NetworkSetupCli.TryRun(args) is int setupExit) Environment.Exit(setupExit);

var options = ServerOptions.Parse(args);
// dev only: --rally-propshow S drives a kart into Jingle Rally's log S seconds into a race (screenshots; JingleRally.Props.cs reads RALLY_PROP_SHOW)
{ int at = Array.IndexOf(args, "--rally-propshow"); if (at >= 0 && at + 1 < args.Length) Environment.SetEnvironmentVariable("RALLY_PROP_SHOW", args[at + 1]); }
// dev only: --rally-critshow S drives a kart into the snowman S seconds into a race (screenshots; JingleRally.CritterPhysics.cs reads RALLY_CRIT_SHOW)
{ int at = Array.IndexOf(args, "--rally-critshow"); if (at >= 0 && at + 1 < args.Length) Environment.SetEnvironmentVariable("RALLY_CRIT_SHOW", args[at + 1]); }

// One real (non-dev) server per machine: two would fight over the hotspot, port 80 and the display port.
// Dev/test servers (--dev) are excluded; they use their own data folders and ports and never touch the hotspot.
System.Threading.Mutex? singleServer = null;
if (!options.Dev)
{
    try
    {
        singleServer = new System.Threading.Mutex(false, @"Global\PartyElephant.Server");
        bool mine;
        try { mine = singleServer.WaitOne(0); } catch (System.Threading.AbandonedMutexException) { mine = true; }
        if (!mine)
        {
            Console.Error.WriteLine("Another Party Elephant server is already running on this computer.");
            Environment.Exit(4);
        }
    }
    catch (UnauthorizedAccessException) { singleServer = null; }   // cannot check: run rather than block the party
}
// --pop-itemtest (dev): every Jingle Pop match runs the item play-test (src/PartyElephant.Core/Minigames/Pop/JinglePop.ItemTest.cs)
if (options.PopItemTest) PartyElephant.Core.Minigames.JinglePop.DevItemTest = true;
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
GC.KeepAlive(singleServer);   // hold the single-server mutex for the whole run

/// <summary>Exposed for WebApplicationFactory-style tests.</summary>
public partial class Program;
