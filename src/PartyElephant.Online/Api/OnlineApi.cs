using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using PartyElephant.Core;
using PartyElephant.Online.Auth;
using PartyElephant.Online.Hosting;
using PartyElephant.Online.Store;

namespace PartyElephant.Online.Api;

public sealed record Credentials(string? Account, string? Password);

/// <summary>A party game's results uploaded by the laptop (<c>POST /api/online/host/results</c>).</summary>
public sealed record PartyResults(string? GameId, List<PartyRound>? Rounds);
public sealed record PartyRound(int Index, string? Minigame, DateTimeOffset? At, int? Field, List<PartyPlacement>? Results);
public sealed record PartyPlacement(string? EmployeeId, int Place, int Points);

/// <summary>
/// The player-facing HTTP API under <c>/api/online</c> (contract "HTTP API"): sign-in, profile, config, speech, the TV state and the
/// party laptop's host API. The admin API is in <see cref="Admin.AdminApi"/>.
/// </summary>
public static class OnlineApi
{
    public const string HostKeyHeader = "X-PE-Host-Key";

    public static IResult Error(int status, string error) => Results.Json(new { ok = false, error }, statusCode: status);

    /// <summary>429 with <c>retryAfter</c> (seconds) in the body and the Retry-After header.</summary>
    private static IResult Throttled(HttpContext http, int seconds)
    {
        http.Response.Headers.RetryAfter = seconds.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return Results.Json(new { ok = false, error = "throttled", retryAfter = seconds }, statusCode: 429);
    }

    public static void Map(WebApplication app)
    {
        var api = app.MapGroup("/api/online");

        // ------------------------------------------------------------------ auth
        api.MapPost("/auth/signin", async (HttpContext http, Credentials input, IDirectoryClient directory, SignInThrottle throttle,
            TmcAuth auth, PlayerStore store, CancellationToken ct) =>
        {
            var r = await VerifyAsync(http, input, directory, throttle, store, "", ct);
            if (r.Error is not null) return r.Error;
            var id = new TmcIdentity(r.User!.EmployeeId, r.User.DisplayName);
            var token = auth.Issue(id);
            auth.WriteCookie(http, token);
            return Results.Ok(new { ok = true, employeeId = id.EmployeeId, name = id.Name, token });
        });

        api.MapGet("/auth/me", (HttpContext http, TmcAuth auth, PlayerStore store, IOptions<OnlineOptions> options) =>
        {
            if (auth.FromRequest(http) is not { } id) return Results.Json(new { ok = false, signedIn = false }, statusCode: 401);
            return Results.Ok(new
            {
                ok = true, signedIn = true, employeeId = id.EmployeeId, name = id.Name,
                admin = options.Value.IsAdmin(id.EmployeeId),
                prefs = store.GetPrefs(id.EmployeeId),
                token = auth.TokenFromRequest(http),
            });
        });

        api.MapPost("/auth/signout", (HttpContext http, TmcAuth auth) =>
        {
            auth.ClearCookie(http);
            return Results.Ok(new { ok = true });
        });

        // ------------------------------------------------------------------ profile
        api.MapGet("/me/prefs", (HttpContext http, TmcAuth auth, PlayerStore store) =>
            auth.FromRequest(http) is { } id ? Results.Ok(store.GetPrefs(id.EmployeeId)) : Error(401, "signIn"));

        api.MapPut("/me/prefs", (HttpContext http, PlayerPrefs prefs, TmcAuth auth, PlayerStore store, OnlineGameHost host) =>
        {
            if (auth.FromRequest(http) is not { } id) return Error(401, "signIn");
            store.UpsertPlayer(id.EmployeeId, id.Name);
            var merged = store.UpdatePrefs(id.EmployeeId, prefs) ?? PlayerPrefs.Empty;
            host.PrefsChanged(id.EmployeeId, merged);
            return Results.Ok(merged);
        });

        api.MapGet("/me/history", (HttpContext http, TmcAuth auth, PlayerStore store) =>
        {
            if (auth.FromRequest(http) is not { } id) return Error(401, "signIn");
            return Results.Ok(new { summary = store.Summary(id.EmployeeId), rounds = store.Rounds(id.EmployeeId, 50) });
        });

        // ------------------------------------------------------------------ config, speech, TV state
        api.MapGet("/config", async (OnlineGameHost host, IOptions<OnlineOptions> options) =>
        {
            var games = await host.Query(s => s.RotationMinigames());
            return Results.Ok(new { tmcAuth = options.Value.RequireTmcAuth, minigames = games, voice = true });
        });

        api.MapGet("/speech/{file}", async (string file, IHostsBridge hosts, HttpContext http, CancellationToken ct) =>
        {
            if (!file.EndsWith(".ogg", StringComparison.Ordinal)) return Results.NotFound();
            var clip = file[..^4];
            if (clip.Length is 0 or > 128 || !clip.All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '-' or '_')) return Results.NotFound();
            var stream = await hosts.OpenClipAsync(clip, ct);
            if (stream is null) return Results.NotFound();
            http.Response.Headers.CacheControl = "public, max-age=86400";
            return Results.Stream(stream, "audio/ogg");
        });

        api.MapGet("/tv/state", async (OnlineGameHost host) =>
        {
            var state = await host.Query(s =>
            {
                var view = OnlineGameHost.TvView(s);
                return new { view, minigames = s.RotationMinigames(), standings = view.Perpetual?.Standings };
            });
            return Results.Json(state, CoreJson.Options);
        });

        // ------------------------------------------------------------------ the party laptop (X-PE-Host-Key)
        var hostApi = api.MapGroup("/host").AddEndpointFilter(async (ctx, next) =>
            HostKeyOk(ctx.HttpContext) ? await next(ctx) : Error(403, "hostKey"));

        hostApi.MapGet("/players", (string? ids, PlayerStore store) =>
        {
            var list = (ids ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct().Take(200).ToList();
            var players = list.Select(id => store.GetPlayer(id) is { } p ? new
            {
                employeeId = p.EmployeeId, name = p.Name, department = p.Department, prefs = p.Prefs, banned = p.Banned,
                summary = store.Summary(p.EmployeeId), rounds = store.Rounds(p.EmployeeId, 30),
            } : null).Where(x => x is not null).ToList();
            return Results.Ok(new { ok = true, players });
        });

        hostApi.MapPost("/results", (PartyResults input, PlayerStore store) =>
        {
            if (string.IsNullOrWhiteSpace(input.GameId) || input.GameId.Length > 64 || input.Rounds is null) return Error(400, "invalid");
            int added = 0;
            foreach (var r in input.Rounds.Take(100))
            {
                if (string.IsNullOrWhiteSpace(r.Minigame) || r.Results is null) continue;
                var entries = r.Results.Where(p => IsEmployeeId(p.EmployeeId)).Select(p => new RoundEntry(p.EmployeeId!.Trim(), p.Place, p.Points)).ToList();
                if (entries.Count == 0) continue;
                added += store.RecordRound("party", input.GameId, r.Index, 0, r.Minigame, r.Field ?? r.Results.Count,
                    r.At ?? DateTimeOffset.UtcNow, entries);
            }
            return Results.Ok(new { ok = true, added });
        });

        hostApi.MapPost("/auth/verify", async (HttpContext http, Credentials input, IDirectoryClient directory, SignInThrottle throttle,
            PlayerStore store, CancellationToken ct) =>
        {
            var r = await VerifyAsync(http, input, directory, throttle, store, "host|", ct);
            if (r.Error is not null) return r.Error;
            return Results.Ok(new { ok = true, employeeId = r.User!.EmployeeId, name = r.User.DisplayName });
        });
    }

    internal static bool IsEmployeeId(string? s) => !string.IsNullOrWhiteSpace(s) && s.Trim().Length <= 32 && s.Trim().All(char.IsAsciiLetterOrDigit);

    private static bool HostKeyOk(HttpContext http)
    {
        var expected = http.RequestServices.GetRequiredService<IConfiguration>()["Host:Key"];
        var given = http.Request.Headers[HostKeyHeader].FirstOrDefault();
        if (string.IsNullOrEmpty(expected) || string.IsNullOrEmpty(given)) return false;
        return CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(given)), SHA256.HashData(Encoding.UTF8.GetBytes(expected)));
    }

    /// <summary>Sign-in check shared by the phones and the party laptop: throttled per address and account; the password is
    /// passed to DirectoryLookup once and never logged or kept.</summary>
    private static async Task<(DirectoryUser? User, IResult? Error)> VerifyAsync(HttpContext http, Credentials input, IDirectoryClient directory,
        SignInThrottle throttle, PlayerStore store, string throttlePrefix, CancellationToken ct)
    {
        var account = (input.Account ?? "").Trim();
        var password = input.Password ?? "";
        if (account.Length is 0 or > 256 || password.Length is 0 or > 512) return (null, Error(400, "invalid"));
        var client = throttlePrefix + TmcAuth.ClientAddress(http);
        if (throttle.Blocked(client, account)) return (null, Throttled(http, (int)SignInThrottle.Window.TotalSeconds));
        var result = await directory.VerifyAsync(account, password, ct);
        switch (result.Outcome)
        {
            case DirectoryOutcome.Unavailable: return (null, Error(503, "directoryDown"));
            case DirectoryOutcome.Throttled: return (null, Throttled(http, 900));
            case DirectoryOutcome.Invalid:
                throttle.Fail(client, account);
                return (null, Error(401, "badCredentials"));
        }
        throttle.Clear(client, account);
        var user = result.User!;
        if (store.IsBanned(user.EmployeeId)) return (null, Error(403, "banned"));
        store.UpsertPlayer(user.EmployeeId, user.DisplayName, user.Mail, user.Department);
        return (user, null);
    }
}
