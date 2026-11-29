using PartyElephant.Net;
using PartyElephant.Server.Game;
using PartyElephant.Server.Portal;
using PartyElephant.Server.Transport;

namespace PartyElephant.Server.Hosting;

/// <summary>
/// Wires the other modules' public entry points into the game server: phone transports (Transport/), the dev
/// endpoint, the Azure room code, and the captive portal client list. The Windows network control and the portal
/// listener themselves are registered by Portal/NetworkServerModule (off with --no-network, and in --dev unless
/// --network is given), so dev and test runs never touch the hotspot or port 80.
/// </summary>
public sealed class PlatformWiring : IServerModule
{
    public int Order => -100;

    public void ConfigureServices(WebApplicationBuilder builder, ServerOptions options) =>
        builder.Services.AddPhoneTransports(builder.Configuration);

    public void Configure(WebApplication app, ServerOptions options)
    {
        if (options.Dev) app.MapPhoneDevEndpoint().RequireHost($"*:{options.DevPort}");

        // Up to 36 phones (PLAN §1); Windows defaults to 8 hotspot clients. Applied by the elevated setup.
        // (Runs before the network module's Configure resolves NetworkControl.)
        if (app.Services.GetService<NetworkOptions>() is { } netOptions && netOptions.SetupMaxClients < 36)
            netOptions.SetupMaxClients = 36;

        var game = app.Services.GetRequiredService<GameHost>();
        game.Captive = app.Services.GetService<ICaptiveClients>();
        var cloud = app.Services.GetService<CloudHostLink>();
        if (cloud is not null) game.RoomCodeChanged += cloud.SetRoom;
    }
}
