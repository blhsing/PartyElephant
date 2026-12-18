using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using PartyElephant.Core;
using PartyElephant.Online.Auth;
using PartyElephant.Online.Hosting;
using PartyElephant.Online.Store;

namespace PartyElephant.Online.Api;

public sealed record Credentials(string? Account, string? Password);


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

        // ------------------------------------------------------------------ the party laptop (X-PE-Host-Key; shapes: docs/TMC_LAPTOP_MODE.md)
        // a wrong or missing key is 403 with no JSON body (the laptop tells it from a wrong password, which is 401 {ok:false})
        var hostApi = api.MapGroup("/host").AddEndpointFilter(async (ctx, next) =>
            HostKeyOk(ctx.HttpContext) ? await next(ctx) : Results.StatusCode(403));

        hostApi.MapGet("/players", (string? ids, PlayerStore store) =>
        {
            var list = (ids ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct().Take(200).ToList();
            var players = list.Select(id => store.GetPlayer(id) is { } p ? new
            {
                employeeId = p.EmployeeId, name = p.Name, department = p.Department, prefs = p.Prefs, banned = p.Banned,
                history = store.Rounds(p.EmployeeId, 200).Select(r => new { game = r.Minigame, place = r.Place, points = r.Points, field = r.Field, at = r.At, source = r.Source }),
                summary = store.Summary(p.EmployeeId),
            } : null).Where(x => x is not null).ToList();
            return Results.Ok(new { ok = true, players });
        });

        hostApi.MapPost("/results", async (HttpContext http, PlayerStore store) =>
        {
            JsonElement body;
            try { body = await JsonSerializer.DeserializeAsync<JsonElement>(http.Request.Body); }
            catch (JsonException) { return Error(400, "invalid"); }
            var rounds = PartyResults.Parse(body);
            if (rounds is null) return Error(400, "invalid");
            int added = 0, valid = 0;
            foreach (var r in rounds.Take(100))
            {
                if (r.Players.Count == 0) continue;
                valid++;
                added += store.RecordRound("party", r.GameId, r.Round, 0, r.Game, r.Field, r.At, r.Players);
            }
            if (valid == 0) return Error(400, "invalid");
            return added == 0 ? Results.Json(new { ok = true, added, duplicate = true }, statusCode: 409) : Results.Ok(new { ok = true, added });
        });

        // gift price lookup for the party laptop: the photo (base64 JPEG) to the model gateway, the items back
        hostApi.MapPost("/gift-price", async (HttpContext http, GatewayGiftPrice gateway, CancellationToken ct) =>
        {
            JsonElement body;
            try { body = await JsonSerializer.DeserializeAsync<JsonElement>(http.Request.Body, cancellationToken: ct); }
            catch (JsonException) { return Error(400, "invalid"); }
            string? Str(string k) => body.ValueKind == JsonValueKind.Object && body.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
            var settings = new PartyElephant.Core.Broadcast.GiftPriceSettings { Model = Str("model") ?? "", Effort = Str("effort") ?? "" }.Normalized();
            var image = Str("image");
            if (image is null || image.Length is 0 or > 6 * 1024 * 1024) return Error(400, "invalid");
            var r = await gateway.PriceAsync(settings.Model, settings.Effort, image, ct);
            return r.Ok
                ? Results.Ok(new { ok = true, model = settings.Model, items = r.Items.Select(i => new { nameZh = i.NameZh, nameEn = i.NameEn, quantity = i.Quantity, lowTwd = i.LowTwd, highTwd = i.HighTwd, confidence = i.Confidence }) })
                : Error(r.Status, r.Error ?? "gateway");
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
