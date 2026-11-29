using System.Reflection;
using Microsoft.AspNetCore.Server.Kestrel.Core;

namespace PartyElephant.Server.Hosting;

/// <summary>
/// Plug-in point for server modules owned by other engineers (Transport/, Portal/) so they never have to edit
/// Program.cs. Any non-abstract class in the Server assembly implementing this interface with a public
/// parameterless constructor is discovered at startup, in <see cref="Order"/> then type-name order.
/// Register phone transports as <c>services.AddSingleton&lt;IPhoneTransport, MyTransport&gt;()</c> (they may take
/// <c>IPhoneLinkSink</c> in their constructor) and the real network control as
/// <c>services.AddSingleton&lt;INetworkControl, …&gt;()</c>; the server falls back to a null object otherwise.
/// </summary>
public interface IServerModule
{
    int Order => 0;
    /// <summary>Return false to skip the module for these options (e.g. dev-only).</summary>
    bool Enabled(ServerOptions options) => true;
    /// <summary>Register services; builder.Configuration gives appsettings / environment.</summary>
    void ConfigureServices(WebApplicationBuilder builder, ServerOptions options) { }
    /// <summary>Add listeners (e.g. the captive portal on :80).</summary>
    void ConfigureKestrel(KestrelServerOptions kestrel, ServerOptions options) { }
    /// <summary>Map endpoints/middleware. Use RequireHost("*:port") or a port check to stay on your listener.</summary>
    void Configure(WebApplication app, ServerOptions options) { }
}

public static class ServerModules
{
    public static List<IServerModule> Discover(ServerOptions options) =>
        typeof(ServerModules).Assembly.GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(IServerModule).IsAssignableFrom(t)
                        && t.GetConstructor(Type.EmptyTypes) is not null)
            .Select(t => (IServerModule)Activator.CreateInstance(t)!)
            .Where(m => m.Enabled(options))
            .OrderBy(m => m.Order).ThenBy(m => m.GetType().FullName, StringComparer.Ordinal)
            .ToList();
}
