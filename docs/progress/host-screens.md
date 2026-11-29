# Progress — host screens (TV UI)

Owner files: `game/src/Screens/**`, `game/src/Ui/**`, `game/assets/ui/**`, `game/i18n/**`, `assets-src/ui/**`,
this file. Everything registers through the spine (`[Screen(ScreenKeys.X)]`, priority 100) and replaces the debug
screens; `--screens=debug` brings those back for comparison.

## Done

UI kit (`game/src/Ui`, namespace `PartyElephant.Game.Ui`), all resolution-independent (SDF shader + vector drawing),
so it stays crisp at 4K:

- `Pal` (palette + 36 player slots: colour, tone pattern, marker shape, text colour), `Players` (slot = join order),
  `Fonts` (Fredoka + jf open 粉圓 fallback: Body / Bold / Black / Spaced), `Kit` (labels, boxes, pop / punch tweens,
  texture + shader cache, avatar-id fallback for bots), `PeTheme` (Godot `Theme`: fonts, LineEdit, scroll bars, tooltips).
- `PanelBox` — the gift-box panel (shader `assets/ui/shaders/panel.gdshader`: rounded box, ink border, inner ring,
  wrapping-paper patterns dots / stripes / diamonds / sparkles / snow, soft shadow, candy underside + gloss, sticker
  edge, dim) with ribbon title tab, corner ornaments, ribbon band; presets Cream / Night / Chip / Ticket.
- `CandyButton` (hover / press / focus / disabled, 8 kinds), `CandyToggle`, `CandySlider`, `Stepper`, segmented choice,
  `Modal` (confirm dialogs), `Icon` (40 vector glyphs), `Bubble` (bauble badge), `SlotMarker` (6 shapes + number),
  `MinigameBadge` (4 drawn badges), `ControlsArt` (animated phone pictograms for the 4 control schemes).
- `PlayerCard` + `RosterGrid` (best-fit grid 1–36, join pop), `ReadyList`, `RankRow` + `RankBoard`, `GiftFrame`
  (polaroid: photo / wrapped / awaiting photo / robbed), `Avatar3D` (glb + toon + outline shaders, animations).
- `Backdrop` (shader `backdrop.gdshader`: gradient, bokeh, sparkle pattern, vignette, stage glow + 3 snow layers),
  `Garland` (pine, bows, baubles, twinkling lights), `Snowdrift`, `ToyTitle` (toy letters), `Fx` (confetti burst /
  rain, sparkles, puffs, shake).
- Blender sprites `game/assets/ui/props/*.png` (512 px, toon + ink + white sticker edge; script
  `assets-src/ui/build_props.py`): 8 gift boxes, 4 bows, 6 baubles, candy cane, holly, star, bell, tree, snowman.

Screens (`game/src/Screens`, namespace `PartyElephant.Game.Screens`):

| Key | Class | What |
|---|---|---|
| `lobby` | `LobbyScreen` | logo, join tickets (Wi-Fi name, password, address, room code), roster 1–36, internet chip, set-up summary, Start, Settings / Network / Host menu, dev bot buttons (`--dev`) |
| `practice` | `PracticeScreen` | title card, goal + rules + animated controls art (other language below), live ready list, "start now" |
| `countdown` | `CountdownScreen` | 3-2-1 toy numerals with shockwave |
| `playing` | `PlayingScreen` | GO! + confetti, round card (fades in split-screen games), time-limit clock, elimination feed |
| `pause` | `PauseScreen` | reasons, waiting players with Kick, Resume / Host menu, 3-2-1 resume countdown |
| `hostMenu` | `HostMenuScreen` | tabs Game (actions, players + kick) / Settings / Save-load / History (list → detail with per-round points and gift photos) / Network; quit |
| — | `SettingsPanel`, `NetworkPanel` | every GameSettings field; internet status, hotspot controls, adapters, provider phone |
| `roundResults` | `RoundResultsScreen` | placements → +points → totals count up → re-sort into the ranking with rank arrows |
| `podium` | `PodiumScreen` | 3D floating snowy island, gift-box steps, staged reveal 3-2-1, win / wave / lose animations, confetti, fanfare, camera push |
| `whiteElephant` | `WhiteElephantScreen` | gallery grid, turn banner, jump-in ring, queue, steal ribbon + flying gift, unwrap reveal card, pips / padlock, Retake, hover preview left / right |
| `finished` | `FinishedScreen` | final ranking, who got what, play again / history / quit |
| `announcer` | `AnnouncerScreen` | toasts (joins, leaves, settings changes, errors) + ribbon flourish on phase change |
| `connecting`, `serverError` | `ConnectingScreen` | logo + status; error panel with Retry / Quit |

i18n: `game/i18n/zh-TW.json` and `en.json` (281 keys each, nested), including `mg.{id}.name|goal|rules|controls` for
the four minigames, `net.problem.*`, `net.err.*`. `assets-src/ui/check_i18n.ps1` verifies that every key used in the
code exists in both files.

## Verification

See the bottom of this file (updated after each run).

## Test hooks (harness only)

- `--menu-tab=game|settings|saves|history|network` with the spine's `--hostmenu-at=S`: opens the host menu on that tab.
- `--history-open`: the history tab opens the newest record.
- `--we-hover=N`: pretends the mouse hovers the N-th gift photo (preview + Retake button).

## How to resume

- Compile: `tools\godot\check.ps1`; after adding textures / shaders: `tools\godot\import.ps1`.
- Whole game: `tools\godot\run.ps1 -GameArgs "--win --mute --dev --bots 12 --no-network --autoplay --rounds 2 --shot-dir=C:\tmp\pe_hs\a12" -Timeout 420`.
- Sprites: `tools\run_blender.ps1 -b --factory-startup --python assets-src\ui\build_props.py [-- name …]`, then import.

## More test hooks

- `--ui-click=T:X:Y;T:X:Y`: scripted mouse clicks at T seconds, in 1920×1080 design coordinates.
- With `--shot-dir`, the podium (after the 1st-place reveal) and the unwrap reveal card save `hs_podium.png` /
  `hs_we_reveal.png` themselves (the autoplay leaves those moments before its own shots).

## Verification (2026-11-29, windowed 1600×900, `--mute --dev --no-network`, bots)

- `tools\godot\check.ps1`: BUILD OK. `assets-src\ui\check_i18n.ps1`: 281 keys in each language, none missing.
- Whole games through `--autoplay`, 0 errors / 0 warnings in the game log each time: 4 bots (zh-TW, trapdoor),
  7 bots (en, glide + trapdoor), 12 bots (en sizzle; zh-TW sizzle + bumper; zh-TW trapdoor + glide), 36 bots (zh-TW,
  bumper, 36-gift white elephant). Every phase screenshot was looked at and the layouts corrected.
- Host menu tabs (settings, network, saves, history detail), pause by focus loss (`--blur-at`) and the 3-2-1 resume
  countdown (`--focus-at`), empty lobby, hover preview (`--we-hover`), scripted clicks (lobby Settings button, rounds
  +, time-limit toggle, minigame toggle, reset-to-defaults confirmation dialog).
- Screenshots: `C:\tmp\pe_hs\` (`a4`, `b12` = 7 bots en, `c12`, `final12`, `a36`, `menu_*.png`, `click_*.png`,
  `blur_*.png`, `attract.png`).

## Not done / not verified

- No real phones: the pause rows for a disconnected / hidden phone with their Kick buttons, the late / left / away
  badges, the provider-phone list and real jump-ins were never seen with live data (the code paths are the same
  lists the bots exercise, but unobserved).
- Network panel only against the `--no-network` null status (`net.disabled`): real adapters, hotspot restart with the
  "phones must rejoin" confirmation and the one-time setup were not exercised.
- Mouse hover and keyboard navigation with real input: hover was tested through `--we-hover`, clicks through
  `--ui-click`; Tab / arrow focus order and the sliders were not driven.
- Not run at 4K or fullscreen (test runs are windowed). Everything is vector / SDF and the podium viewport renders at
  window pixels, so it should hold, but it is unseen.
- Save, load, delete and the hotspot fields were not clicked (the save list was only seen empty).
- Audio was always muted in tests: sound ids are checked against the manifest by name only.
- DESIGN §8 "gift-wrap wipe" is a ribbon flourish over the new screen, not a covering wipe (the router swaps screens
  at once). No 3D avatars in the lobby (portraits only); 3D avatars are on the podium.

## Added later the same day

- **Internet source (PLAN §6)** in `NetworkPanel`: card A "This laptop connection" (network name, kind, band chip,
  internet state, the upstream notices from `notices`, buttons *Choose Wi-Fi network…*, *Other adapters…*, *Use the
  laptop connection* → `useLaptop`) and card B "A player phone" (provider list → `requestUplink`). The card in use
  (`source` = laptop | phone) gets a green border and an "In use" chip. The Wi-Fi chooser sends `wifiScan`, shows the
  `wifiNetworks` event (signal bars from `signalPercent`, lock, band chip, saved / connected, radar channel 52–144,
  `needsSignIn`, enterprise = not joinable), asks for the password when the network is secured and not saved, then
  `wifiJoin{ssid,password?}`; success = `net` update with that `upstreamName`, failure = error reply, `networkError`
  event or `problem` wifiJoinFailed / dfsChannel. All keys of NETWORK.md §6 are in both i18n files (327 keys each).
  Seen only with made-up data (`--net-wifi --net-wifi-demo`) and the `--no-network` status: never against a real scan.
- **Avatar reactions (PLAN §4)**: `Ui/AvatarAdapter.cs` (+ `Situation` names) is the single place the screens ask an
  avatar to react: `React(Avatar3D, situation)` (podium: first / second / third / crowd / last), `Portrait(avatarId,
  situation)` and `PopEmote(layer, position, situation)` — an emote sticker that stands in for gestures on 2D screens
  (lobby join, ready, rank up / down, white elephant turn / steal / robbed / unwrap / jump-in nerves). The shared
  `AvatarActor` (game/src/Characters, ARCHITECTURE §6) was not published when this was written; switching to it means
  editing only that file (and `Avatar3D` if the actor replaces the node).
- More test hooks: `--net-wifi` (open the Wi-Fi chooser with the network tab), `--net-wifi-demo` (made-up scan list).

## After the lead's review (ec2f17f)

- Podium: the top three stand on their boxes from the first frame (the reveal makes each jump and cheer in turn);
  everyone else is on taller risers behind / beside the boxes; only the top three get name + score labels, all others
  a slot marker, and a marker that a big label would cover is hidden. Checked at 4, 12 and 36
  (`C:\tmp\pe_hs\pod4|pod12|pod36\hs_podium*.png`).
- Slots come from the server's `PlayerView.Slot` (fallback: join order when it is negative) — `Ui/Pal.cs` `Players`.
- Spine edits (allowed by the lead): `I18n.In(key, lang)` in `game/src/Spine/I18n.cs`, used by `PracticeScreen`;
  autoplay podium dwell 5 → 8 s in `game/src/Spine/Autoplay.cs`.
- Still open: ARCHITECTURE §6 (AvatarActor) was not published at this point, so `AvatarAdapter` / `PodiumScreen`
  still use `Ui.Avatar3D`.
