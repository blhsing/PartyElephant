using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;
using PartyElephant.Online.Api;
using PartyElephant.Online.Auth;
using PartyElephant.Online.Hosting;
using PartyElephant.Online.Store;

namespace PartyElephant.Online.Admin;

public sealed record BanRequest(string? EmployeeId, bool On = true);

/// <summary>
/// The admin API under <c>/api/online/admin</c> (contract "Admin"; payloads as documented in the header of
/// tools/online-admin-mock.mjs, which the admin UI in <c>wwwroot-admin/</c> codes against). Access: the TMC cookie (or
/// <c>?auth=</c>) of an employee in <see cref="OnlineOptions.Admins"/>; 401 <c>signIn</c> when not signed in, 403 <c>notAdmin</c>.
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

        admin.MapGet("/state", async (OnlineGameHost host) => Results.Ok(await host.AdminStateAsync()));

        admin.MapGet("/settings", async (OnlineGameHost host) => Results.Ok(await SettingsView(host)));

        admin.MapPut("/settings", async (HttpContext http, OnlineGameHost host) =>
        {
            JsonObject? body;
            try { body = await JsonSerializer.DeserializeAsync<JsonObject>(http.Request.Body); }
            catch (JsonException) { body = null; }
            if (body is null) return OnlineApi.Error(400, "badJson");
            var known = await host.Query(s => s.Options.KnownMinigames().ToList());
            // start from the current settings: fields left out keep their value
            var merged = JsonSerializer.SerializeToNode(host.Settings, JsonSerializerOptions.Web)!.AsObject();
            foreach (var (k, v) in body)
                if (k != "known" && merged.ContainsKey(k)) merged[k] = v?.DeepClone();
            var errors = new Dictionary<string, string>();
            void Range(string k, double lo, double hi)
            {
                if (merged[k] is not JsonValue v || !v.TryGetValue(out double d) || !double.IsFinite(d) || d < lo || d > hi) errors[k] = "range";
            }
            Range("minPlayers", 0, 36); Range("practiceCapSeconds", 0, 600); Range("podiumSeconds", 1, 600);
            Range("idleGraceSeconds", 0, 600); Range("rallyLaps", 1, 9);
            Range("banterQuietSeconds", 0, 120); Range("banterGapSeconds", 0, 600); Range("lobbyChatGapSeconds", 0, 600);
            if (merged["minigames"] is JsonArray games)
            {
                if (!games.Any(g => g is JsonValue gv && gv.TryGetValue(out string? id) && known.Contains(id!))) errors["minigames"] = "empty";
            }
            else if (merged["minigames"] is not null) errors["minigames"] = "empty";
            OnlineSettings? requested = null;
            if (errors.Count == 0)
            {
                try { requested = merged.Deserialize<OnlineSettings>(JsonSerializerOptions.Web); }
                catch (JsonException) { return OnlineApi.Error(400, "badJson"); }
            }
            if (errors.Count > 0 || requested is null) return Results.Json(new { ok = false, errors }, statusCode: 400);
            await host.ApplySettingsAsync(requested);
            return Results.Ok(new { ok = true, settings = await SettingsView(host) });
        });

        admin.MapPost("/skip", async (OnlineGameHost host) => Results.Ok(new { ok = true, done = await host.Query(s => s.Skip()) }));

        admin.MapPost("/reset", async (OnlineGameHost host) => Results.Ok(new { ok = true, done = await host.Query(s => s.ResetRotation()) }));

        admin.MapPost("/ban", async (BanRequest input, OnlineGameHost host) =>
        {
            if (!OnlineApi.IsEmployeeId(input.EmployeeId)) return OnlineApi.Error(400, "invalid");
            await host.BanAsync(input.EmployeeId!.Trim(), input.On);
            return Results.Ok(new { ok = true, employeeId = input.EmployeeId.Trim(), banned = input.On });
        });

        admin.MapGet("/players", (string? q, PlayerStore store) => Results.Ok(new
        {
            players = store.PlayerList(q).Select(x => new
            {
                employeeId = x.Player.EmployeeId, name = x.Player.Name, lastSeen = x.Player.LastSeen, rounds = x.Rounds, banned = x.Player.Banned,
                department = x.Player.Department,
            }),
        }));

        admin.MapGet("/players/{id}", (string id, PlayerStore store) =>
        {
            if (store.GetPlayer(id) is not { } p) return Results.Json(new { ok = false }, statusCode: 404);
            var summary = store.Summary(id);
            return Results.Ok(new
            {
                employeeId = p.EmployeeId, name = p.Name, banned = p.Banned, lastSeen = p.LastSeen, department = p.Department, mail = p.Mail,
                prefs = p.Prefs,
                perGame = summary.Minigames.Select(m => new { game = m.Minigame, rounds = m.Played, wins = m.Wins, avgPlace = m.AvgPlace, points = m.Points }),
                rounds = store.Rounds(id, 500).Select(r => new { game = r.Minigame, place = r.Place, of = r.Field, points = r.Points, date = r.At, source = r.Source }),
                rotations = store.Rotations(id, 200).Select(r => new { rotation = r.Rotation, date = r.FinishedAt, place = r.Place, of = r.Field, points = r.Points }),
            });
        });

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

    private static async Task<object> SettingsView(OnlineGameHost host)
    {
        var s = host.Settings;
        var known = await host.KnownMinigamesAsync();
        var games = s.Minigames ?? (await host.Query(x => x.Options.KnownMinigames().ToArray()));
        return new
        {
            minPlayers = s.MinPlayers, practiceCapSeconds = s.PracticeCapSeconds, podiumSeconds = s.PodiumSeconds,
            idleGraceSeconds = s.IdleGraceSeconds, minigames = games, rallyLaps = s.RallyLaps,
            writerEnabled = s.WriterEnabled, voiceEnabled = s.VoiceEnabled, hostLanguages = s.HostLanguages ?? ["zh-TW"],
            banterQuietSeconds = s.BanterQuietSeconds, banterGapSeconds = s.BanterGapSeconds, lobbyChatGapSeconds = s.LobbyChatGapSeconds,
            known,
        };
    }

    /// <summary><c>{ok, checks:{directory, tts, writer, tunnel, ...}, game, store, uptimeSeconds, memoryMB}</c>; each check
    /// <c>{state:'ok'|'degraded'|'down'|'disabled', ms, detail, checkedAt}</c>.</summary>
    public static async Task<object> HealthAsync(OnlineGameHost host, IDirectoryClient directory, PlayerStore store, IHostsBridge hosts,
        IEnumerable<IOnlineHealthProbe> probes, CancellationToken ct)
    {
        var checks = new Dictionary<string, HealthCheck>();
        checks["directory"] = directory is DirectoryClient dc ? await dc.CheckAsync(ct)
            : directory.Enabled ? HealthCheck.Ok(null, "configured") : HealthCheck.Down("not configured");
        try { foreach (var (k, v) in await hosts.HealthAsync(ct)) checks[k] = v; }
        catch (Exception ex) { checks["tts"] = HealthCheck.Down(ex.GetType().Name); }
        foreach (var p in probes)
        {
            try { checks[p.Name] = await p.CheckAsync(ct); }
            catch (Exception ex) { checks[p.Name] = HealthCheck.Down(ex.GetType().Name); }
        }
        checks.TryAdd("tunnel", HealthCheck.Disabled("not used: the game runs on this server (the intranet link is the bridge line)"));

        bool loopOk;
        var sw = Stopwatch.StartNew();
        try { loopOk = await host.Query(_ => true).WaitAsync(TimeSpan.FromSeconds(3), ct); }
        catch (Exception) { loopOk = false; }
        var (avg, max) = host.TickStats;
        object storeLine;
        try
        {
            var (players, rounds, rotations) = store.Counts();
            storeLine = new { ok = true, players, rounds, rotations };
        }
        catch (Exception ex) { storeLine = new { ok = false, problem = ex.GetType().Name }; }
        using var proc = Process.GetCurrentProcess();
        return new
        {
            ok = loopOk,
            checks,
            game = new { ok = loopOk, loopMs = sw.ElapsedMilliseconds, tickAvgMs = Math.Round(avg, 3), tickMaxMs = Math.Round(max, 3), connections = host.ConnectionCount, tvViewers = host.TvViewerCount, loop = host.LoopStats },
            store = storeLine,
            uptimeSeconds = (long)(DateTimeOffset.UtcNow - host.StartedAt).TotalSeconds,
            memoryMB = proc.WorkingSet64 / (1024 * 1024),
            managedMB = GC.GetTotalMemory(false) / (1024 * 1024),
        };
    }
}
