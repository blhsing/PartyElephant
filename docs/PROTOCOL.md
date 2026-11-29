# Party Elephant — message protocol

All messages are UTF-8 JSON objects with a type field `t`, camelCase members. Each module owns its section; add,
don't rewrite others'. Binary data (gift photos) is base64 in JSON chunks (§2.6) — simple and good enough.

## 1. Identity

- `playerKey`: 128-bit random, base64url, created and kept by the phone (`localStorage`, origin = the Azure page).
  Private: identifies the player to the laptop server. Never shown to other phones or the TV.
- `playerId`: small int assigned by the server per game session; public.
- `room`: 6-character code (A–Z without I/O, 2–9) chosen by the laptop and kept in settings; shown on the TV.

## 2. Phone ⇄ laptop server (over WebRTC data channel or Azure relay — same messages)

Owner: server (semantics) + transport (delivery). Transport guarantees ordered delivery per phone and tells the
server `connected(connId)` / `disconnected(connId)`.

### 2.1 Phone → server
| t | fields | when |
|---|---|---|
| `hello` | `playerKey`, `name?`, `avatarId?`, `lang`, `client` (`portal`\|`browser`), `ua` | on every (re)connect |
| `claim` | `playerId` | "That's me" after a portal→browser switch (only for a disconnected player) |
| `setName` | `name` | lobby / waiting-for-next-minigame only |
| `setAvatar` | `avatarId` | same |
| `ready` | `ready` (bool) | practice |
| `in` | `sx`,`sy`,`b`,`tx`,`ty`,`f`,`seq` (= `PlayerInput`) | while a minigame runs (≤60/s; may be dropped/unreliable) |
| `vis` | `visible` (bool) | page visibility / focus change |
| `quit` | — | player quits (after confirmation on the phone) |
| `we` | `act`: `unwrap` \| `steal` + `giftId` | white elephant, own turn |
| `photo` | `upId`, `seq`, `last`, `data` (base64 JPEG chunk ≤ 48 KB) | gift photo upload |
| `getPhoto` | `giftId`, `size` (`thumb`\|`full`) | view a gift photo |
| `uplink` | `ssid`, `password` | provider phone hands its hotspot credentials to the laptop |
| `prefs` | `lang` | language change |

### 2.2 Server → phone
| t | fields |
|---|---|
| `welcome` | `playerId`, `you` (PlayerView), `taken` (avatarIds), `phase`, `lang` |
| `reject` | `reason` (`nameTaken`\|`avatarTaken`\|`kicked`\|`full`\|`locked`), `detail?` |
| `state` | `phase`, `you`, `players` (PlayerView[]), `minigame?` (MinigameInfo + rules i18n key), `paused`, `pauseReason?`, `round`, `rounds`, `taken` |
| `fb` | PhoneFeedback (≤ 20/s, only on change) |
| `we` | WhiteElephantView (whole, on change) |
| `photo` | `giftId`, `size`, `seq`, `last`, `data` |
| `photoReq` | `giftId`, `forPlayerId` — any phone may take this photo now |
| `toast` | `key`, `args` |

PlayerView: `id`, `name`, `avatarId`, `points`, `rank`, `connected`, `ready`, `left` (quit), `late` (waits for
next minigame), `isProvider`.

## 3. Godot display ⇄ server (`ws://127.0.0.1:47800/display`)

Owner: server + godot-spine.

Server → display: `session` (full SessionView on any change, coalesced 50 ms), `frame` (`game`, `tick`, `data` =
`IMinigame.Snapshot()`, 30–60 Hz while a minigame runs), `event` (`name`, `data`: `playerJoined`, `playerLeft`,
`eliminated`, `roundResults`, `settingsChanged`, `photoAdded`, `steal`, `unwrap`, …), `net` (NetworkStatus).

Display → server: `host` with `cmd` and arguments: `start`, `forceStart`, `pause`, `resume`, `kick{playerId}`,
`settings{GameSettings}`, `save{name}`, `load{name}`, `listSaves`, `history`, `historyGet{gameId}`,
`retake{giftId}`, `weCancelTurn`, `network{…}` (network module), `focus{focused}` (window focus → auto pause),
`newGame`.

Gift photos for the display: `GET http://127.0.0.1:47800/photos/{giftId}.jpg?size=thumb|full`.

## 4. Laptop ⇄ Azure (`wss://test-officialwebsite.azurewebsites.net/PartyElephant/api/host?room=CODE`)

Owner: transport. (To be specified by the transport module.)

## 5. Phone ⇄ Azure (`wss://…/PartyElephant/api/play?room=CODE`)

Owner: transport. (To be specified by the transport module.)
