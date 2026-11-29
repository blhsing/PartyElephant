# Party Elephant — message protocol

All messages are UTF-8 JSON objects with a type field `t`, camelCase members. Each module owns its section; add,
don't rewrite others'. Binary data (gift photos) is base64 in JSON chunks (§2.6) — simple and good enough.

## 1. Identity

Owner: server (core-server engineer).

- `playerKey`: 128-bit random, base64url, created and kept by the phone (`localStorage`, origin = the Azure page).
  Private: identifies the player to the laptop server. Never shown to other phones or the TV (in no view or
  history). A player may own several keys (portal popup + browser, after a `claim`). Max 128 characters.
- `playerId`: small int assigned by the server per game session; public. Kept across save/restore and `newGame`.
- `room`: 6-character code (A–Z without I/O, 2–9) chosen by the laptop and kept in settings (`roomCode`); shown on
  the TV.
- `giftId`: `<gameId>-<n>` (e.g. `20261224-201500-ab12-3`), globally unique; it is also the photo id
  (`photos\<giftId>.jpg`, `photos\<giftId>.thumb.jpg`).
- JSON everywhere: camelCase members, enums as camelCase strings (`"roundResults"`, `"perOwner"`), null members
  omitted. Use `PartyElephant.Core.CoreJson.Options` (Godot deserializes with the same options).

## 2. Phone ⇄ laptop server (over WebRTC data channel or Azure relay — same messages)

Owner: server (semantics) + transport (delivery). Transport guarantees ordered delivery per phone and tells the
server `connected(connId)` / `disconnected(connId)`. The server hands every message to `IPhoneTransport.Send` as a
pre-serialized `System.Text.Json.JsonElement` (already camelCase); transports write its raw text.
Dev (`--dev`): the same messages, one JSON object per text frame, on `ws://localhost:47801/ws`; a bare test phone
is at `http://localhost:47801/__dev`.

### 2.1 Phone → server
| t | fields | when |
|---|---|---|
| `hello` | `playerKey`, `name?`, `avatarId?`, `lang`, `client` (`portal`\|`browser`), `ua`, `vibration?` (bool) | on every (re)connect; nothing else is accepted before it |
| `claim` | `playerId` | "That's me" after a portal→browser switch (target must be disconnected; the requesting phone must not be registered yet) |
| `setName` | `name` | lobby, waiting late joiner, or before first registering |
| `setAvatar` | `avatarId` | same (ids starting `bot:` are reserved for bots) |
| `ready` | `ready` (bool) | practice |
| `in` | `sx`,`sy`,`b`,`tx`,`ty`,`f`,`seq` (= `PlayerInput`) | while a minigame runs (≤60/s; may be dropped/unreliable; an older `seq` is ignored) |
| `vis` | `visible` (bool) | page visibility / focus change |
| `quit` | — | player quits (after confirmation on the phone); answered with `bye{reason:"quit"}` |
| `rejoin` | — | a player who quit comes back (also automatic on their next `hello`) |
| `we` | `act`: `unwrap` \| `steal` + `giftId` \| `jump` | white elephant: unwrap/steal on your own turn; `jump` ("I will go next!") during the jump-in countdown — answered with `weJump` |
| `photo` | `upId`, `seq` (0,1,2… in order), `last`, `data` (base64 JPEG chunk ≤ 48 KB) | gift photo upload (any phone; ≤ 12 MB) |
| `getPhoto` | `giftId`, `size` (`thumb`\|`full`) | view a gift photo |
| `uplink` | `ssid`, `password` | provider phone hands its hotspot credentials to the laptop (after `uplinkReq`) |
| `prefs` | `lang?`, `vibration?` (bool) | language / vibration change (the phone also persists both locally) |

### 2.2 Server → phone
| t | fields |
|---|---|
| `welcome` | `playerId`, `you` (PlayerView), `registered` (name and avatar set), `canEdit` (may rename / re-pick now), `taken` (avatarIds), `phase`, `lang`, `room` |
| `reject` | `reason` (`nameTaken`\|`avatarTaken`\|`kicked`\|`full`\|`locked`\|`invalid`), `detail?` (`name`\|`avatar`\|`claim`\|`playerKey`). `kicked`/`full` are followed by the connection closing. A `hello` whose name/avatar is taken still gets `welcome` (unregistered) followed by the `reject`s |
| `state` | `phase`, `you`, `registered`, `canEdit`, `playing` (you take part in the current minigame), `players` (PlayerView[]), `minigame?` (MinigameInfo + `rulesKey` = `mg.<id>.rules`), `paused`, `pauseReason?`, `pauseReasons` ([{`reason`, `playerId?`}]), `resumeIn?` (whole seconds), `round`, `rounds`, `lastRound`, `phaseEndsIn?` (whole seconds: countdown, round results), `lastResults?` (during `roundResults`), `taken`, `room`. Sent only when changed (≤ 10/s) |
| `fb` | `state?`, `progress?`, `lives?`, `hint?` — the current minigame cue (an `fb` with none of them = clear); `haptic?`, `strength?` (0..1). Cue fields ≤ 20/s, on change. **Haptics are one-shot events**: never coalesced away, at most one per `fb`, at most one per 66 ms per phone (later ones queue), not sent to players with vibration off |
| `we` | `view`: WhiteElephantView (whole, on change) |
| `photo` | `giftId`, `size`, `seq`, `last`, `data` (base64 chunk ≤ 48 KB), `missing?` (true: no such photo) |
| `photoReq` | `giftId?` (null = the gift being unwrapped), `forPlayerId`, `retake` — any phone may take this photo now |
| `photoAck` | `upId`, `ok`, `giftId?`, `retake?`, `error?` (`sequence`\|`tooLarge`\|`notAnImage`\|`notWanted`) |
| `weJump` | `ok`, `reason?` (`taken`: someone else jumped in first \| `notEligible`: you rank lower than the next player, already had your turn, or quit \| `notOpen`: no countdown running, e.g. a robbed player goes next) |
| `toast` | `key`, `args` (`toast.settingsChanged`, `toast.weNotAllowed`) |
| `uplinkReq` | — the host chose this phone to provide internet: turn its hotspot on and send `uplink` |
| `bye` | `reason` (`quit`\|`replaced` — another connection took over this player) |

Haptic names: minigames use `Contracts.Haptics` (`tap`, `tick`, `go`, `bump`, `hit`, `out`, `win`, `cooking`,
`flipNow`, `land`, `dash`, `warning`; `PhoneFeedback.Vibrate` without a name is sent as `tap`). The server adds
`go` (every participant, when a round starts playing), `tap` (ready toggle acknowledged), `win` (round winners),
`yourTurn` (white elephant: your turn, also after being robbed), `stolen` (white elephant: your gift was taken) and
`yourChance` (white elephant: a jump-in countdown opened and you may jump in).

PlayerView: `id`, `name`, `avatarId` (bots: `bot:N`), `points`, `rank` (1-based and unique; 0 in the lobby),
`connected`, `ready`, `left` (quit or kicked; stays in the ranking), `late` (waits for the next minigame),
`isProvider`, `isBot`, `hidden`, `kicked`, `playing`, `squaredPoints`, `joinSeq`, `roundPoints` (int or null per
round index), `lang`, `vibration`.

WhiteElephantView: `order` (turn order, worst-ranked first; quitters excluded), `queue` (still to get a fresh turn),
`currentPlayerId?` (null during the jump-in window), `turn` (`jumpWindow`\|`choosing`\|`awaitingPhoto`\|`done`),
`forbiddenGiftId?` (just taken from the current
player: no immediate steal-back in this chain), `stealable` (giftIds the current player may steal), `canUnwrap`,
`gifts` ([GiftView: `giftId`, `number`, `ownerId`, `unwrappedBy`, `stealCount`, `locked`, `photoVersion` (append
`?v=` to photo URLs to bypass caches after a retake), `ownerHistory`]), `stealLimit`, `stealLimitScope`
(`perOwner`: a player who has been robbed N times keeps whatever they hold now — their gift is locked;
`perGift`: a gift stolen N times is locked), `timesRobbed` ({playerId: n}), `retakeGiftId?`, `wrapped`, `log` (acts `unwrap`, `steal`, `jump`),
`jumpInSeconds`, `nextInLineId?`, `jumpSecondsLeft?`, `jumpEligible` (playerIds), `jumpedBy?`, `jumpedOver?`.

Jump-in countdown (PLAN §5): before each fresh turn (including the first) the turn state is `jumpWindow` for
`jumpInSeconds` (paused time does not count). Eligible: players still waiting for their turn, not quit, ranked
higher than `nextInLineId`. The first `we{act:"jump"}` the server receives wins: the jumper takes this turn and
their own later turn is used up; `nextInLineId` stays next and the next hand-off opens a new window. No window when
a robbed player goes next, when the setting is 0, or when nobody is eligible. A save restored mid-window restarts
the countdown.

## 3. Godot display ⇄ server (`ws://127.0.0.1:47800/display`)

Owner: server + godot-spine. Several displays may connect; all get the same stream.

Server → display:
| t | fields |
|---|---|
| `hello` | `server`, `protocol` (1), `dev`, `devUrl?`, `dataDir`, `photoUrl` (template) — first message |
| `session` | `view`: full SessionView, on any change (coalesced 50 ms) |
| `frame` | `game` (minigame id), `tick`, `practice`, `data` = `IMinigame.Snapshot()` (≈60 Hz during practice/countdown/playing) |
| `event` | `name`, `data` (below) |
| `net` | `status` (NetworkStatus), `portalProblem?` (captive portal i18n key, e.g. `net.problem.portalPort`) — on connect and on change |
| `reply` | `cmd`, `id` (echoed), `ok`, `data?`, `error?` — answer to every `host` command |

SessionView: `version`, `gameId`, `phase` (`lobby`\|`practice`\|`countdown`\|`playing`\|`roundResults`\|`podium`\|
`whiteElephant`\|`finished`), `paused`, `pauseReasons` ([{`reason`: `phoneDisconnected`\|`phoneHidden`\|
`hostUnfocused`\|`manual`, `playerId?`}]), `resumeIn?` (seconds left of the 3-s resume countdown), `round`
(1-based), `rounds`, `roundsPlayed`, `minigameOrder`, `minigame?` (MinigameInfo), `rulesKey?`, `phaseEndsIn?`,
`lastRound`, `playSeconds`, `timeLeftSeconds?`, `players` (PlayerView[], join order), `lastResults?` ({`round`,
`minigameId`, `placements`: [{`playerId`, `place`, `points`}]}), `whiteElephant?` (WhiteElephantView, kept in
`finished`), `settings` (GameSettings), `takenAvatars`, `endedByTimeLimit`.

GameSettings: `minigames`, `rounds`, `timeLimitMinutes?`, `timeLimitMode` (`abort`\|`finish`), `whiteElephant`,
`stealLimit`, `stealLimitScope`, `jumpInSeconds` (0..60, default 5, 0 = off), `language` (`zh-TW`\|`en`), `musicOn`, `musicVolume` (0..1), `sfxOn`,
`sfxVolume`, `hotspotName`, `hotspotPassword`, `roomCode`, `uplink?`, `display` ({string: string}, free-form
window/display preferences owned by the Godot game).

Events (`event.name` → `data`): `phase` {phase, round}, `gameStarted` {order}, `roundStarting` {round, minigame,
restart}, `roundResults` (RoundResultView), `ready` {playerId, ready}, `playerJoined` {playerId, late},
`playerUpdated`, `playerLeft` {playerId, removed}, `playerReturned`, `playerKicked`, `playerClaimed`,
`playerConnected`, `playerDisconnected`, `eliminated` {playerId, quit}, `paused` {reasons}, `resuming` {seconds},
`resumed`, `timeLimitAbort` {round}, `settingsChanged` {changes: SettingsChange[], adjusted: setting keys clamped by
the mid-game rules}, `whiteElephantStarted` {order}, `weTurn` {playerId, robbed?, cancelled?}, `weSkipped`,
`unwrap` {playerId, giftId}, `steal` {playerId, giftId, fromPlayerId}, `photoRequest` {giftId?, forPlayerId,
retake?}, `photoAdded` {giftId, retake, photoVersion}, `weJumpWindow` {nextPlayerId, eligible, seconds}, `weJumped`
{playerId, overPlayerId}, `whiteElephantDone`, `gameFinished` {gameId}, `newGame`,
`restored`, `networkError` {op, error}.

Display → server: `{t:"host", cmd, id?, …}`:
| cmd | arguments | notes |
|---|---|---|
| `start` | — | lobby → first practice (needs ≥ 1 player) |
| `forceStart` | — | practice → countdown without waiting for Ready |
| `next` | — | skip round results; leave the podium (→ white elephant or finished) |
| `pause` / `resume` | — | resume also waives phones that are still away (they pause the game again on their next drop) |
| `focus` | `focused` | Godot window focus (unfocused → auto pause) |
| `kick` | `playerId` | only while paused (`error: "notPaused"`) |
| `settings` | `settings` (GameSettings) | reply `data`: {settings (effective), changes, adjusted}; saved to settings.json. Hotspot name/password take effect only with `network{op:"restartHotspot"}` after the host confirms |
| `resetSettings` | — | defaults, keeping hotspot name/password, room code and uplink |
| `save` / `load` / `deleteSave` | `name` | `load` restarts a mid-minigame round from practice, manually paused |
| `listSaves` | — | `data`: [{name, savedAt, phase, players, round, rounds}] |
| `history` / `historyGet` | — / `gameId` | `data`: [HistorySummary {gameId, finishedAt, players, rounds, winner}] / HistoryRecord |
| `retake` | `giftId` (null cancels) | the next photo from any phone replaces it |
| `weCancelTurn` | — | awaiting photo → back to choosing; jump-in window → same as `weSkipCountdown`; otherwise skip the current player to the end of the queue |
| `weSkipCountdown` | — | end the jump-in countdown now: the next player in line starts |
| `newGame` | — | fresh lobby with the same (non-quit) players and settings |
| `addBots` / `removeBot` | `count` / `playerId` | dev and tests |
| `getSession` | — | `data`: SessionView |
| `network` | `op`: `status` \| `startHotspot` \| `stopHotspot` \| `restartHotspot` \| `setup` \| `uninstallSetup` \| `useAuto` \| `adapters` (reply `data` = upstream candidates) \| `useAdapter{adapter, playerId?}` \| `requestUplink{playerId}` (sends `uplinkReq` to that phone) | results of slow operations arrive as `net` updates or `event networkError` |

HistoryRecord (`history\<gameId>.json`): `gameId`, `startedAt`, `finishedAt`, `settings`, `minigameOrder` (played
rounds), `ranking` ([{id, name, avatarId, rank, points, squaredPoints, left, kicked, isBot, joinedAt,
roundPoints}]), `rounds` ([{index, minigameId, placements, finishedAt}]), `settingsChanges` ([{at, round, phase,
key, oldValue, newValue}], raw JSON values, password masked), `gifts` ([{giftId, photoId, number, finalOwnerId,
unwrappedBy, stealCount, ownerHistory}]), `whiteElephantLog`, `endedByTimeLimit`.

Gift photos for the display: `GET http://127.0.0.1:47800/photos/{giftId}.jpg?size=thumb|full` (thumb ≤ 320 px,
full ≤ 1600 px, JPEG, EXIF orientation applied). Health: `GET /health`.

## 4. Laptop ⇄ Azure (`wss://test-officialwebsite.azurewebsites.net/PartyElephant/api/host?room=CODE`)

Owner: transport. (To be specified by the transport module.)

## 5. Phone ⇄ Azure (`wss://…/PartyElephant/api/play?room=CODE`)

Owner: transport. (To be specified by the transport module.)

## Minigame frames

Owner: minigame-sims (`src/PartyElephant.Core/Minigames/**`). These are the `data` of a display `frame` message
(`IMinigame.Snapshot()`), serialized with System.Text.Json web defaults (camelCase). C# record types live in
`PartyElephant.Core.Minigames` (`SizzleFrame`, `GlideFrame`, `TrapdoorFrame`, `BumperFrame`) so the Godot side can
deserialize into them directly. Units: metres, seconds, radians; floats rounded to 0.01 (angles/quaternions 0.001).
Largest frames measured with 36 bots: sizzle ≈ 5.4 KB, glide ≈ 3.9 KB, bumper ≈ 3.5 KB, trapdoor ≈ 2.4 KB.

**Common**
- `t`: simulation tick (60 per second since the minigame started).
- `ev`: recent events `{t, k, p}` = tick, kind, playerId (`-1` = none). An event stays in every frame for 20 ticks
  so a 30 Hz stream never misses one; the renderer plays each event once by remembering the highest `t` it
  handled (several events can share a `t`). Kinds common to all games: `quit` (player left), `end` (game over).
- Every participant appears in the per-player list in every frame (also when out), in the order passed to `Start`.

**Phone feedback** (`PhoneFeedback`, sent as `fb`): `state`, `progress`, `lives`, `vibrate`, `hint`, `haptic`,
`hapticStrength`. `haptic` is set only on the tick the effect happens (one-shot); `vibrate` stays true for 6 ticks
after a key moment as the generic fallback, so a 20 Hz on-change sender sees it once. Hint keys (i18n, phone UI
owns the texts): `mg.common.watch`, `mg.common.respawning`, `mg.sizzle.hintWait`, `mg.sizzle.hintFlip`,
`mg.sizzle.hintDone`, `mg.sizzle.hintWeak` (flick harder), `mg.sizzle.hintStrong` (flicked too hard),
`mg.sizzle.hintTilt` (pan tilted while the cube was in the air), `mg.glide.hint`, `mg.trapdoor.hint`,
`mg.trapdoor.hintCount`, `mg.bumper.hint`. States: sizzle `cooking|flipNow|air|lost|done|out`; glide
`flying|hit|respawn|out|won`; trapdoor `move|countdown|respawn|out|won`; bumper `rolling|dashReady|respawn|out|won`;
any game `spectate` for an unknown player id.

### sizzle — `SizzleFrame`
```
{ t, tm (s elapsed), cap (s safety limit, 0 in practice),
  pn: [ { id, sl (slot = split cell), s, f, q:[x,y,z,w], x, z, h, c:[6 ints], nd, tx, ty } ], ev }
```
- `s`: 0 cooking, 1 face done ("flip now"), 2 in the air, 3 lost (cube flying off the pan), 4 all six done, 5 quit.
- `f`: local face index resting on the pan. Cube-local faces: 0 +X, 1 −X, 2 +Y, 3 −Y, 4 +Z, 5 −Z (a new cube
  starts with face 3 down and `q` = identity).
- `q`: cube orientation quaternion, cube-local → world (Y up, +Z away from the camera); slerped by the sim while
  airborne, so the renderer can apply it directly.
- `x`, `z`: cube offset from the pan centre (non-zero only while flying off, `s` = 3); `h`: height above the pan.
- `c`: cook level per local face in percent: 0 raw, 100 cooked, up to 200 = burnt look (overcooking is harmless).
- `nd`: faces fully cooked; `tx`, `ty`: pan tilt as the phone reports it (to tilt the pan model).
- Events: `cooked` (a face just finished; sizzle sound), `flip`, `hop` (flick too weak), `land`, `lost`,
  `newcube`, `done`.

### glide — `GlideFrame`
```
{ t, tm, r (tunnel radius), v (forward speed m/s), dz (distance flown, for scrolling),
  g: [ { id, x, y, z, rl, pt, l, s } ],
  sw: [ { id, k, z, g:[x,y,r, ...], b:[x,y,r, ...] } ], ev }
```
- Flock flies along +Z at z = 0; tunnel cross-section is the XY circle of radius `r` (Y up). Gliders: `x`, `y`
  position, `z` 0 (drifts back while falling), `rl` bank (+ = right), `pt` pitch (+ = nose up), `l` lives (0..3),
  `s` 0 flying, 1 blinking (just hit, invulnerable), 2 falling, 3 out (hide).
- Swarms: `z` = distance ahead (spawn at 80, pass the flock at 0, dropped below −6). `k` 0 = wall: everything in
  the tunnel is blocked except the gap circles in `g`; 1 = scatter: balls in `b`; 2 = giant: first ball in `b` is
  the giant, then small ones. `g`/`b` are flat triplets `[x, y, radius]`.
- Events: `hit` (lost a life), `out` (last life), `bump` (gliders bumped hard), `swarm` (spawned), `spawn`
  (practice respawn).

### trapdoor — `TrapdoorFrame`
```
{ t, ri (pillar radius = inner floor edge), ro (outer floor edge), w (wave, 1-based), wn (wave cap),
  ph, cd, a, av, k, sw, pl: [ { id, x, y, z, r, s } ], ev }
```
- Ring floor in the XZ plane around the pillar at the origin; angles are `atan2(z, x)`.
- `ph`: `sweep` (sector turning, no countdown yet), `count` (countdown running, `cd` = seconds left 5..0),
  `drop` (frozen, trapdoors open), `rest`.
- Danger: `k` sectors (1 or 2, evenly spaced) of width `sw` rad; the first is centred at angle `a`; `av` = angular
  velocity (rad/s, + counter-clockwise; 0 while frozen) so the renderer can extrapolate between frames.
- Players: `x`, `z` position, `y` height (negative while falling), `r` facing yaw `atan2(vz, vx)`, `s` 0 standing,
  1 walking, 2 falling, 3 out (hide).
- Events: `count` (countdown started), `freeze` (sector frozen, doors open), `fell`, `spawn`.

### bumper — `BumperFrame`
```
{ t, r (platform radius now), tm, b: [ { id, x, y, z, vx, vz, s, d } ], ev }
```
- Round platform in the XZ plane centred on the origin; ball radius 0.6. `x`, `z` position, `y` height (negative
  while falling), `vx`, `vz` velocity (for rolling rotation), `s` 0 rolling, 1 dashing, 2 falling, 3 out (hide),
  `d` dash readiness 0..1.
- Events: `hit` (`p` = the player knocked harder), `dash`, `fell`, `spawn`.

## Network (owner: network module)

- `net` (server → display) carries `NetworkStatus` (`src/PartyElephant.Net/Contracts/INetworkControl.cs`). `problem`
  is an i18n key (list in `docs/NETWORK.md` §6); `setupDone` false ⇒ offer the one-time setup (UAC).
- Phone `uplink{ssid,password}` → `INetworkControl.UsePhoneUplinkAsync`. Validation: SSID 1–32 UTF-8 bytes, password
  8–63 printable ASCII or 64 hex digits. The provider phone must then leave the game Wi-Fi and stay on mobile data
  (relay path), otherwise it shares the laptop's internet back to the laptop (no internet).
- Captive portal redirect (HTTP 302 from `http://<probe host>/…` on the hotspot):
  `https://test-officialwebsite.azurewebsites.net/PartyElephant/?room=CODE`, optionally `&cp=TOKEN` when the server
  enables `CaptivePortalOptions.AppendClientToken`; a page that receives `cp` may send it in `hello` (`cp` field,
  proposal) so the server can call `ICaptiveClients.MarkJoinedByToken(cp)`.
