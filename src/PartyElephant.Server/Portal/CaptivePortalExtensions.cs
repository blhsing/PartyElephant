using System.Net.Sockets;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PartyElephant.Net;
using PartyElephant.Net.Contracts;

namespace PartyElephant.Server.Portal;

public static class CaptivePortalExtensions
{
    /// <summary>
    /// Registers the captive portal: <see cref="ICaptiveClients"/> (singleton) and, with
    /// <see cref="CaptivePortalOptions.SelfHost"/> (default), its own listener on 0.0.0.0:80 as a hosted service.
    /// If an <see cref="INetworkControl"/> is registered, its MAC lookup guards against reused IPs.
    /// </summary>
    public static IServiceCollection AddCaptivePortal(this IServiceCollection services, Action<CaptivePortalOptions>? configure = null)
    {
        services.AddOptions<CaptivePortalOptions>();
        if (configure is not null) services.Configure(configure);
        services.AddSingleton(sp =>
        {
            var net = sp.GetService<INetworkControl>();
            return new CaptiveClients(net is null ? null : net.MacForIp);
        });
        services.AddSingleton<ICaptiveClients>(sp => sp.GetRequiredService<CaptiveClients>());
        services.AddSingleton<CaptivePortalHandler>();
        services.AddHostedService<CaptivePortalHostedService>();
        return services;
    }

    /// <summary>Registers <see cref="INetworkControl"/> (Windows hotspot / upstream control) as a singleton;
    /// it is disposed on shutdown, which stops the game hotspot and restores the user's Wi-Fi and hotspot settings.</summary>
    public static IServiceCollection AddPartyElephantNetwork(this IServiceCollection services, Action<NetworkOptions>? configure = null)
    {
        var o = new NetworkOptions();
        configure?.Invoke(o);
        services.AddSingleton(o);
        services.AddSingleton(sp => new NetworkControl(o, sp.GetService<ILoggerFactory>()));
        services.AddSingleton<INetworkControl>(sp => sp.GetRequiredService<NetworkControl>());
        return services;
    }

    /// <summary>
    /// Mount mode (<see cref="CaptivePortalOptions.SelfHost"/> = false): every request arriving on the portal port
    /// is answered by the portal, before routing. The server must also listen on that port
    /// (<c>builder.WebHost.ConfigureKestrel(k =&gt; k.ListenAnyIP(80))</c>). Call early in the pipeline.
    /// In self-host mode this is a no-op.
    /// </summary>
    public static IApplicationBuilder MapCaptivePortal(this IApplicationBuilder app)
    {
        var o = app.ApplicationServices.GetRequiredService<IOptions<CaptivePortalOptions>>().Value;
        if (o.SelfHost) return app;
        var handler = app.ApplicationServices.GetRequiredService<CaptivePortalHandler>();
        return app.UseWhen(ctx => ctx.Connection.LocalPort == o.Port, b => b.Run(handler.HandleAsync));
    }
}

/// <summary>Runs the portal on its own Kestrel instance so a failure to bind port 80 is reported
/// (<see cref="ICaptiveClients.Problem"/> = <c>net.problem.portalPort</c>) instead of stopping the server.</summary>
internal sealed class CaptivePortalHostedService(
    IOptions<CaptivePortalOptions> options,
    CaptivePortalHandler handler,
    CaptiveClients clients,
    ILoggerFactory loggers) : IHostedService, IAsyncDisposable
{
    public const string PortProblem = "net.problem.portalPort";
    private readonly ILogger _log = loggers.CreateLogger<CaptivePortalHostedService>();
    private WebApplication? _app;

    public async Task StartAsync(CancellationToken ct)
    {
        var o = options.Value;
        if (!o.SelfHost) return;
        var b = WebApplication.CreateSlimBuilder(new WebApplicationOptions { Args = [], ApplicationName = "PartyElephant.Portal" });
        b.Logging.ClearProviders();
        b.Services.AddSingleton(loggers);
        b.WebHost.ConfigureKestrel(k => k.Listen(o.ListenAddress, o.Port));
        b.WebHost.UseSetting(WebHostDefaults.PreventHostingStartupKey, "true");
        b.WebHost.UseSetting(WebHostDefaults.ServerUrlsKey, "");
        var app = b.Build();
        app.Run(handler.HandleAsync);
        try
        {
            await app.StartAsync(ct);
            _app = app;
            clients.Problem = null;
            _log.LogInformation("Captive portal listening on {Address}:{Port}", o.ListenAddress, o.Port);
        }
        catch (Exception ex) when (ex is IOException or SocketException || ex.InnerException is SocketException)
        {
            clients.Problem = PortProblem;
            _log.LogError("Captive portal could not listen on {Address}:{Port} ({Error}); phones will not get the sign-in popup",
                o.ListenAddress, o.Port, ex.Message);
            await app.DisposeAsync();
        }
    }

    public async Task StopAsync(CancellationToken ct)
    {
        if (_app is not null) await _app.StopAsync(ct);
    }

    public async ValueTask DisposeAsync()
    {
        if (_app is not null) await _app.DisposeAsync();
    }
}
