# Intranet bridge and intranet TV relay

Work items 3 and 5 of [AZURE_GAME_SERVER_PLAN.md](AZURE_GAME_SERVER_PLAN.md). Once the online game runs on Azure (inside `PartyElephant.Cloud`), two of its services exist only on the intranet:
- **DirectoryLookup:** TMC sign-in, at `http://172.16.10.192:18700/directory/v1/verify` (and `/directory/v1/health`), with a Bearer key.
- **Qwen3-TTS:** the host voices, at `http://172.16.6.62:8190/v1/audio/speech`, with a Bearer key. It's shared in production, so the bridge never floods it.

The intranet entry `http://aiservices/PartyElephant/` also becomes a **TV broadcast only** page of the Azure game.

## Design

```
aiservices: PartyElephantOnline (Online:Mode=bridge)                        Azure: PartyElephant.Cloud
  TunnelListener ──HTTP transport (POST up / long-poll down) via Skyhigh──►  /PartyElephant/_bridge/_tunnel/http/...
  Kestrel (HTTP/2 server on each link connection)   ◄── HTTP/2 requests ───  IntranetBridge (HTTP/2 client, SocketsHttpHandler
    /bridge/directory/verify  → DirectoryLookup (direct, + Directory:Key)       ConnectCallback = a link connection)
    /bridge/directory/health  → DirectoryLookup (direct, no key)              named HttpClients "directory", "tts"
    /bridge/tts/speech        → Qwen3-TTS (direct, + Tts:Key, 2 at a time)    BridgeHealthProbe "bridge"
    /bridge/ping              → agent state                                   TvPump
    /bridge/tv/control (WS)   → wanted TV languages            ──────────►     subscribes once per language to the game's
    /bridge/tv/feed?lang (WS) ◄ the game's TV feed, one per language ◄─────    own /online/ws?role=tv&relay=1
  local 127.0.0.1:18130 (IIS: http://aiservices/PartyElephant/)
    /  → /?tv=1 (TV view only), /online/ws?role=tv (fan-out), /api/online/{config,tv/state,speech/*}, static files
```

- **Direction:** aiservices can only connect outward, through Skyhigh (`http://192.9.200.22:9090`), which TLS-inspects and strips WebSocket upgrades. So the bridge reuses the internet tunnel's client unchanged (`src/PartyElephant.Online/Tunnel`), pointed at `{Internet:FrontUrl}_bridge`. With `Transport=http` (or `auto`) it is the HTTP transport, as today.
- **Reversed HTTP/2:** over each link connection, Azure is the HTTP/2 client and the agent's Kestrel is the server. This is the same mechanism the tunnel uses to carry the game today, so Azure can send requests to the agent. HTTP/2 PINGs every 20 s/30 s find dead connections. The agent reopens them with backoff (1 s, doubling to 30 s).
- **Allow-list:** the agent answers only the routes above, and only on link connections (`TunnelConnectionFeature`). Each request must carry `X-Bridge-Key` (the link key, checked in constant time). Anything else gets 404, and a missing or wrong key gets 401. On the local address, `/bridge/*` doesn't exist.
- **Keys:** only the agent adds the Directory and TTS keys. Azure never has them, and the agent forwards only `Content-Type` and `Accept`, so an `Authorization` header from Azure is dropped.
- **Limits:**

  | Route | Request body | Answer | Timeout |
  |---|---|---|---|
  | Directory | 16 KB | 256 KB | 20 s |
  | TTS | 16 MB (reference clips) | 32 MB | 180 s, waiting for a slot included |
| Gateway | 8 MB | 4 MB | 120 s, waiting for a slot included (2 at a time) |

- **Model gateway (gift prices):** `POST /bridge/gateway/responses` forwards to the `Gateway:Url` configured in the agent's
  secrets.json (plus `Gateway:Key` as Bearer when set; unset URL = route answers notConfigured). Azure reaches it through the
  named client "gateway"; the party laptop asks `POST /api/online/host/gift-price` (host key) and never sees the gateway.
  The provider is chosen in the host menu's model settings (endpoints.json `giftPrice`: codex / openai / anthropic / online,
  model, effort); nothing about a particular installation's gateway is in the code.

  At most `Bridge:TtsConcurrency` (2) TTS calls go to aiml03 at once.
- **No proxy to the intranet:** the agent calls DirectoryLookup and TTS with `UseProxy=false`. aiservices has a machine-wide squid proxy in its environment variables, and it 403s intranet addresses.
- **Fail fast:** when no link is open, a call waits at most `Bridge:WaitSeconds` (3 s), then throws `HttpRequestException` (503) "Intranet bridge is not connected." Sign-in then shows "directory unavailable", and the hosts fall back to captions. The game keeps running.

### Intranet TV relay
- The agent serves the phone page with the TV view forced: any `/`, `/index.html` without `tv=1` redirects to `?tv=1`, and `room=` is dropped. Sign-in, the player API, admin and phone sockets are refused (`auth/me` answers 401, so there's no Admin button).
- A local TV socket `/online/ws?role=tv&lang=` counts as demand for its language. The agent tells Azure over `/bridge/tv/control` (`{"langs":[...]}`, on change and every 15 s). A language stays wanted while a TV watches it, and for `Bridge:TvLingerSeconds` (30 s) afterwards.
- For each wanted language, Azure's `TvPump` opens **one** subscription to its own game (`ws://127.0.0.1:{port}/PartyElephant/online/ws?role=tv&lang=..&relay=1`, or `Bridge:TvSourceUrl`). It streams every message over the link to `/bridge/tv/feed?lang=`. The link carries one feed per language, however many TVs watch.
- The agent fans each message out to the local TVs of that language. A TV that joins mid-stream first gets the cached `hello`, `session`, `standings` and latest full `views`, then the live stream.
- When a feed ends (link drop, Azure restart), the local TVs are closed with **1012**: they show "reconnecting" and reopen. A TV that connects while there is no feed waits up to 8 s for one, then gets 503 and retries.
- **Speech clips:** `/api/online/speech/{clip}.ogg` is fetched from the public Azure site through `Internet:Proxy` (a plain HTTPS GET passes Skyhigh) and cached in memory (64 MB). `tv/state` and `config` are answered from the cached feed.

## Interface (Azure side, `src/PartyElephant.Cloud/Bridge/`)
- `services.AddIntranetBridge(IConfiguration)`: idempotent. It registers nothing when not configured, and callers then use direct clients. Otherwise it registers:
  - `IntranetBridge`;
  - the named `HttpClient`s "directory" and "tts" via `IHttpClientFactory`, without a `BaseAddress`. Call the usual absolute URLs (`{Directory:Url}/directory/v1/verify` and `/directory/v1/health`, `{Hosts:Tts:Url}/v1/audio/speech`); the handler maps by client name and path, and ignores the host. Other paths answer 404 locally;
  - an `IOnlineHealthProbe` named "bridge" (`PartyElephant.Online.Hosting.IOnlineHealthProbe`): link up or down, the round trip of a `/bridge/ping`, and the last error;
  - the `TvPump` hosted service.
- `app.UseIntranetBridge()`: the link endpoints `/_bridge/_tunnel/connect`, `/_bridge/_tunnel/http/...` and `/_bridge/_tunnel/status` (no secrets). Place it after `UsePathBase` and `UseWebSockets`, next to `UseTunnelFront`.
- Timeouts belong to the caller: `HttpClient.Timeout` and per-call tokens. The handler honours cancellation and imposes no shorter limit; the agent's own limits are 20 s for the directory and 180 s for TTS.

## Configuration
**Azure** (App Settings, or `appsettings.Local.json` written at deploy):

| Setting | Meaning |
|---|---|
| `Bridge:Key` | The link key: the same value as the inventory row "PartyElephant prod internet tunnel key". Or set `Bridge:Enabled=true` to use `Tunnel:Key`. |
| `Bridge:WaitSeconds` | How long a call waits for the link. Default 3. |
| `Bridge:HttpIdleSeconds` | Default 60. |
| `Bridge:TvRelay` | Default true. |
| `Bridge:TvSourceUrl` | Default: this app's own loopback address and path base. |
| `Bridge:EventLog` | Default `%HOME%\LogFiles\partyelephant-bridge.log`. |

**aiservices** (`PartyElephantOnline` service, `secrets.json` as today):

| Setting | Source or default |
|---|---|
| `Online:Mode=bridge` | Service environment `PEONLINE_Online__Mode=bridge`, set by `Install-Online.ps1 -Mode bridge`. |
| `Internet:Key` | `secrets.json`. |
| `Internet:FrontUrl`, `Internet:Proxy`, `Internet:Transport=http` | `appsettings.json`. |
| `Directory:Key`, `Tts:Key` | `secrets.json`. |
| `Online:DirectoryUrl` | Default `http://172.16.10.192:18700/`. |
| `Tts:Url` | Default `http://172.16.6.62:8190`. |
| `Bridge:FrontUrl` | Default `{Internet:FrontUrl}_bridge`. |
| `Bridge:PublicUrl` | Default `Internet:FrontUrl`. |
| `Bridge:TtsConcurrency` | Default 2. |
| `Bridge:DirectoryTimeoutSeconds` | Default 20. |
| `Bridge:TtsTimeoutSeconds` | Default 180. |
| `Bridge:TvRelay` | Default true. |
| `Bridge:TvMaxClients` | Default 300. |
| `Bridge:TvLingerSeconds` | Default 30. |

## Install (at cutover, not before)
1. Azure: set `Bridge:Key` (or `Bridge:Enabled=true`) and deploy the Cloud app.
2. aiservices: `powershell -NoProfile -ExecutionPolicy Bypass -File deploy\online\Install-Online.ps1 -Mode bridge`. This uses the same package, service, data folder and `secrets.json`. The service then runs no game.
3. Check:
   - `http://127.0.0.1:18130/PartyElephant/api/health` on aiservices shows `mode: bridge` and the link connections;
   - `https://test-officialwebsite.azurewebsites.net/PartyElephant/_bridge/_tunnel/status` shows `connected: true`;
   - the admin health line "bridge" is ok;
   - `http://aiservices/PartyElephant/` opens the TV view.
4. IIS (AppFront) keeps pointing `/PartyElephant/` at `127.0.0.1:18130`; it is not a redirect.
5. Undo: `Install-Online.ps1` (default `-Mode game`).

## Tests
`dotnet run --project deploy/bridge-harness` runs all of it in one process, over the HTTP transport through `BufferingProxy` (strips upgrades, buffers answers):
- fake Azure (`AddIntranetBridge`), the real agent (`OnlineApp.Build` with `Online:Mode=bridge`), and fake DirectoryLookup, TTS and game TV feed;
- the allow-list, key injection, body limits, TTS concurrency;
- outages: directory down, agent stopped and restarted, link dropped at Azure;
- the TV relay: one upstream per language, late joiners, languages kept apart, the forced TV page, 1012 and re-feed after a link drop, upstreams closing after the linger.

Unit tests: `tests/PartyElephant.Online.Tests/BridgeTests.cs`.

## Fixes to shared code found by the harness
- **Tunnel client** (`TunnelTransport.cs`, `HttpTunnelStream.Ended`): when an HTTP-transport session ends, the Kestrel connection is aborted after 1 s. Before this fix, Kestrel kept it open while WebSocket streams were still on it, so a connection slot stayed dead. After a front restart, the link now comes back in about 1 s instead of 7 s or more, and all its connections come back, not just one. This also helps today's internet tunnel.
- **`WsPipe`**: after sending its close frame, the socket waits up to 2 s for the peer's answer before cancelling. Cancelling at once aborted the socket, and the close code (4401, 1012 ...) could be lost.
