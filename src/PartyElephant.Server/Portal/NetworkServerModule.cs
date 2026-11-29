using Microsoft.Extensions.DependencyInjection;
using PartyElephant.Net.Setup;
using PartyElephant.Server.Game;
using PartyElephant.Server.Hosting;

namespace PartyElephant.Server.Portal;

/// <summary>
/// Network module plug-in (discovered by <see cref="ServerModules"/>): registers the real
/// <see cref="PartyElephant.Net.Contracts.INetworkControl"/> (Windows Mobile Hotspot, upstream switching, elevated
/// setup) and the captive portal on 0.0.0.0:80 (own listener). Skipped with <c>--no-network</c>, and in
/// <c>--dev</c> unless <c>--network</c> is also given, so desktop/bot test runs never touch the laptop's hotspot,
/// Wi-Fi or port 80 (the server then uses its NullNetworkControl).
/// </summary>
public sealed class NetworkServerModule : IServerModule
{
    public const string ForceSwitch = "--network";

    public int Order => 100;

    public bool Enabled(ServerOptions options)
    {
        // Elevated setup child (`--pe-net-setup ...`): run it and exit before any listener, hotspot or game loop
        // starts. Discovery runs before the host is built, so this is safe even if Program.cs does not call
        // NetworkSetupCli.TryRun itself.
        var args = Environment.GetCommandLineArgs();
        if (NetworkSetupCli.TryRun(args) is int code) Environment.Exit(code);
        return !options.NoNetwork && (!options.Dev || args.Contains(ForceSwitch));
    }

    public void ConfigureServices(WebApplicationBuilder builder, ServerOptions options)
    {
        builder.Services.AddPartyElephantNetwork();
        builder.Services.AddCaptivePortal();
    }

    public void Configure(WebApplication app, ServerOptions options)
    {
        var clients = app.Services.GetRequiredService<CaptiveClients>();
        var host = app.Services.GetService<GameHost>();
        if (host is not null) clients.RoomCodeProvider ??= () => host.Session.Settings.RoomCode;
    }
}
