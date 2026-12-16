using System.Diagnostics;
using System.Text;
using Microsoft.Extensions.Options;
using PartyElephant.Online.Api;
using PartyElephant.Online.Auth;
using PartyElephant.Online.Hosting;
using PartyElephant.Online.Store;

namespace PartyElephant.Online.Admin;

public sealed record BanRequest(string? EmployeeId, bool On = true);

/// <summary>
/// The admin API under <c>/api/online/admin</c> (contract "Admin"): the TMC cookie (or <c>?auth=</c>) of an employee in
/// <see cref="OnlineOptions.Admins"/>; anyone else gets 401 (not signed in) or 403. The admin UI (<c>/admin/</c>) is another
/// helper's static page.
/// </summary>
public static class AdminApi
{
    public static void Map(WebApplication app)
    {
        var admin = app.MapGroup("/api/online/admin").AddEndpointFilter(async (ctx, next) =>
        {
            var http = ctx.HttpContext;
            var id = http.RequestServices.GetRequiredService<TmcAuth>().FromRequest(http);
            if (id is null) return OnlineApi.Error(401, "signIn");
            if (!http.RequestServices.GetRequiredService<IOptions<OnlineOptions>>().Value.IsAdmin(id.EmployeeId)) return OnlineApi.Error(403, "notAdmin");
            return await next(ctx);
        });

        admin.MapGet("/state", async (OnlineGameHost host) => Results.Json(await host.AdminStateAsync(), Core.CoreJson.Options));

        admin.MapGet("/settings", (OnlineGameHost host) => Results.Ok(host.Settings));

        admin.MapPut("/settings", async (OnlineSettings settings, OnlineGameHost host) => Results.Ok(await host.ApplySettingsAsync(settings)));

        admin.MapPost("/skip", async (OnlineGameHost host) => Results.Ok(new { ok = await host.Query(s => s.Skip()) }));

        admin.MapPost("/reset", async (OnlineGameHost host) => Results.Ok(new { ok = await host.Query(s => s.ResetRotation()) }));

        admin.MapPost("/ban", async (BanRequest input, OnlineGameHost host) =>
        {
            if (!OnlineApi.IsEmployeeId(input.EmployeeId)) return OnlineApi.Error(400, "invalid");
            await host.BanAsync(input.EmployeeId!.Trim(), input.On);
            return Results.Ok(new { ok = true, employeeId = input.EmployeeId.Trim(), banned = input.On });
        });

        admin.MapGet("/players", (string? q, PlayerStore store) => Results.Ok(new { players = store.SearchPlayers(q) }));

        admin.MapGet("/players/{id}", (string id, PlayerStore store) =>
            store.GetPlayer(id) is { } p
                ? Results.Ok(new { player = p, summary = store.Summary(id), rounds = store.Rounds(id, 500) })
                : OnlineApi.Error(404, "notFound"));

        admin.MapGet("/export.csv", (HttpContext http, PlayerStore store) =>
        {
            var sw = new StringWriter();
            store.ExportCsv(sw);
            http.Response.Headers.ContentDisposition = $"attachment; filename=\"partyelephant-online-{DateTime.Now:yyyyMMdd-HHmm}.csv\"";
            return Results.Bytes([.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(sw.ToString())], "text/csv; charset=utf-8");
        });

        admin.MapGet("/health", async (OnlineGameHost host, IDirectoryClient directory, PlayerStore store, IHostsBridge hosts,
            IEnumerable<IOnlineHealthProbe> probes, CancellationToken ct) => Results.Ok(await HealthAsync(host, directory, store, hosts, probes, ct)));
    }

    public static async Task<object> HealthAsync(OnlineGameHost host, IDirectoryClient directory, PlayerStore store, IHostsBridge hosts,
        IEnumerable<IOnlineHealthProbe> probes, CancellationToken ct)
    {
        var lines = new Dictionary<string, object?>();
        bool loopOk;
        try { loopOk = await host.Query(_ => true).WaitAsync(TimeSpan.FromSeconds(3), ct); }
        catch (Exception) { loopOk = false; }
        var (avg, max) = host.TickStats;
        lines["game"] = new { ok = loopOk, tickAvgMs = Math.Round(avg, 3), tickMaxMs = Math.Round(max, 3), connections = host.ConnectionCount, tvViewers = host.TvViewerCount };
        lines["directory"] = directory is DirectoryClient dc
            ? new { ok = dc.Enabled && dc.LastProblem is null, configured = dc.Enabled, lastReached = dc.LastReached, problem = dc.LastProblem }
            : new { ok = directory.Enabled, configured = directory.Enabled, lastReached = (DateTimeOffset?)null, problem = (string?)null };
        try
        {
            var (players, rounds, rotations) = store.Counts();
            lines["store"] = new { ok = true, players, rounds, rotations };
        }
        catch (Exception ex) { lines["store"] = new { ok = false, problem = ex.GetType().Name }; }
        try { foreach (var (k, v) in await hosts.HealthAsync(ct)) lines[k] = v; }
        catch (Exception ex) { lines["hosts"] = new { ok = false, problem = ex.GetType().Name }; }
        foreach (var p in probes)
        {
            try { lines[p.Name] = await p.CheckAsync(ct); }
            catch (Exception ex) { lines[p.Name] = new { ok = false, problem = ex.GetType().Name }; }
        }
        using var proc = Process.GetCurrentProcess();
        return new
        {
            ok = loopOk,
            uptimeSeconds = (long)(DateTimeOffset.UtcNow - host.StartedAt).TotalSeconds,
            memoryMB = proc.WorkingSet64 / (1024 * 1024),
            managedMB = GC.GetTotalMemory(false) / (1024 * 1024),
            lines,
        };
    }
}
