using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PartyElephant.Server.Contracts;

namespace PartyElephant.Server.Transport;

public static class TransportServiceCollectionExtensions
{
    /// <summary>Registers the phone transports: "webrtc" (direct data channels) and "relay" (through Azure or the
    /// local dev endpoint), the Azure host link (hosted service) and the dev endpoint. Each transport is
    /// registered as <see cref="IPhoneTransport"/> and as its concrete type. The server must register its
    /// <see cref="IPhoneLinkSink"/>; it is resolved on first use, so the sink may depend on the transports.</summary>
    public static IServiceCollection AddPhoneTransports(this IServiceCollection services, IConfiguration configuration)
    {
        var opt = new PhoneTransportOptions();
        configuration.GetSection(PhoneTransportOptions.Section).Bind(opt);
        services.AddSingleton(opt);
        services.AddSingleton<SinkAccessor>();
        services.AddSingleton<PeerRouter>();
        services.AddSingleton<RelayPhoneTransport>();
        services.AddSingleton<WebRtcPhoneTransport>();
        services.AddSingleton<IPhoneTransport>(sp => sp.GetRequiredService<WebRtcPhoneTransport>());
        services.AddSingleton<IPhoneTransport>(sp => sp.GetRequiredService<RelayPhoneTransport>());
        services.AddSingleton<CloudHostLink>();
        services.AddHostedService(sp =>
        {
            if (opt.LibraryLogging) SIPSorcery.LogFactory.Set(sp.GetRequiredService<ILoggerFactory>());
            return sp.GetRequiredService<CloudHostLink>();
        });
        services.AddSingleton<LocalPlayEndpoint>();
        return services;
    }

    /// <summary>Maps the dev phone endpoint (same envelopes as Azure's /api/play). Call on the dev listener only
    /// (127.0.0.1:47801), together with static files for web/play. Requires app.UseWebSockets().</summary>
    public static IEndpointConventionBuilder MapPhoneDevEndpoint(this IEndpointRouteBuilder app, string pattern = "/api/play") =>
        app.Map(pattern, ctx => ctx.RequestServices.GetRequiredService<LocalPlayEndpoint>().HandleAsync(ctx));
}
