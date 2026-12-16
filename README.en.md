<p align="center">
  <img src="docs/media/logo.png" width="820" alt="Party Elephant 派對大象 logo: the winking elephant mascot in a Santa hat">
</p>

<p align="center"><a href="README.md">繁體中文</a> · <b>English</b></p>

<p align="center"><a href="LICENSE"><img src="https://img.shields.io/badge/code-MIT-blue.svg" alt="Code license: MIT"></a> <a href="NOTICE.md"><img src="https://img.shields.io/badge/music-CC%20BY--NC%204.0-orange.svg" alt="Music: CC BY-NC 4.0 (non-commercial)"></a></p>

**Party Elephant** is a Christmas party game for up to **36 players**. One Windows laptop runs the game on the TV;
everyone plays on their own phone's browser, with nothing to install. Join the laptop's Wi-Fi and the game opens on
the phone by itself. Six minigames (among them two 3D kart games that the TV covers like a **live sports broadcast**),
a running ranking and a podium are followed by an optional **white elephant gift exchange**, where players unwrap and
steal real gifts in reverse ranking order. Each unwrapped gift is photographed with a phone and cropped automatically.

The game is bilingual (Traditional Chinese / English) but shows one language at a time, on the TV, on every phone
and in the installer.

Between parties there is **Party Elephant Online**: an always-on game in the browser that plays all six minigames in
rotation, with no laptop needed. Coworkers sign in with their TMC account and drop in or out whenever they like (see
[Party Elephant Online](#party-elephant-online)).

> Status: playable end to end with bots and scripted test phones on the development laptop. It has **not yet been
> tested with real phones** at a party. See [System requirements and status](#system-requirements-and-status).

## Contents

- [Features](#features)
- [How to play at a party](#how-to-play-at-a-party)
- [Party Elephant Online](#party-elephant-online)
- [The host screen (TV)](#the-host-screen-tv)
- [The phone controller](#the-phone-controller)
- [The six minigames](#the-six-minigames)
- [Live broadcast](#live-broadcast)
- [White elephant gift exchange](#white-elephant-gift-exchange)
- [Scoring and ranking](#scoring-and-ranking)
- [Bots and demo mode](#bots-and-demo-mode)
- [Saving, history and settings](#saving-history-and-settings)
- [Install, repair, uninstall](#install-repair-uninstall)
- [System requirements and status](#system-requirements-and-status)
- [Build from source](#build-from-source)
- [Project layout](#project-layout)
- [Credits and licenses](#credits-and-licenses)
- [Architecture](#architecture)

## Features

- **Up to 36 players** on one TV, each on their own phone. Players who arrive late join at the next minigame.
- **Phones as controllers**, with no app: motion controls (tilt, flick) where a game needs them, an on-screen stick
  and buttons elsewhere, and vibration on Android.
- **Four original minigames**: Sizzle Cube (36-way split screen), Glide Academy, Trapdoor Twirl and Bumper Bash,
  with lively bots, physics pop-ups, trapdoors that really open, and splashes.
- **Two 3D kart games** for up to 36 players: **Jingle Rally**, a race over two snowy tracks with off-road shortcut
  trails, critters that get bowled over and logs you can shove, and **Jingle Pop**, a balloon battle in an outdoor
  winter arena. Both have Christmas items (18 in Rally, 17 in Pop) with textured 3D models, and talents. Each phone shows its own **3D
  chase view** and is the steering wheel.
- **Live broadcast on the TV** for the kart games: an automatic director cuts between the fights, plays **replays**
  with the live race in a corner inset, calls out overtakes and lead changes, and ends on a reel of the best moments.
- **Practice before every round.** Each game first runs as a no-score sandbox while the rules are shown on the TV
  and the phones. The round starts when everyone taps Ready.
- **Points and ranking** after every round, with an animated 3D podium at the end.
- **White elephant**: gifts are unwrapped and stolen in reverse ranking order. Higher-ranked players can take a
  turn early during a jump-in countdown, and a steal limit decides when a gift is safe. Every gift is photographed,
  and the photo is cropped to the gift by a local AI model.
- **Easy joining**: connecting to the laptop's Wi-Fi opens the game in the phone's sign-in popup (captive portal).
  Players can also type the address and the room code.
- **72 chibi characters** with expressions and gestures that react to the game: cheering, sulking, dizzy, sneaky
  when stealing, love-struck when unwrapping.
- **Bots** fill empty places, at four skill levels; in the kart games each bot also has its own driving personality.
  **Demo mode** plays the game by itself on the TV until someone
  joins.
- **Pause, kick, save and load at any time.** All settings are remembered. A history of every game keeps the
  final ranking and who got which gift, with photos.
- **Installer** with repair and a clean uninstall that undoes every system change it made.
- **Party Elephant Online**: an always-on game for the whole company, from the internet or the intranet. Sign in with
  a TMC account, play under your real name, and keep your character, kart and settings between visits. A desktop
  browser shows the TV broadcast. Each rotation of the six minigames has its own ranking and podium.

## How to play at a party

**You need:** the Windows laptop with Party Elephant installed, a TV connected over HDMI, an internet connection
for the laptop, and one phone per player.

1. **Start the game** from the Start menu. It opens fullscreen on the TV and starts a Wi-Fi hotspot. The lobby
   shows the **Wi-Fi name, the password, the address and the room code** as text.
2. **Players join the Wi-Fi** on their phones. Most phones then show a "sign in to network" popup that opens
   straight into the game. If no popup appears, open the browser and go to
   `https://test-officialwebsite.azurewebsites.net/PartyElephant/`, then enter the room code from the TV. Windows
   laptops and Firefox never get the popup (so the host laptop keeps its own internet detection); they use the
   address.
3. **Each player enters a name and picks a character.** Names and characters are unique in a game. A name can be up
   to about 4 Chinese characters or 10 letters, and the phone shows how much room is left as you type. The phone
   remembers both for next time.
4. **The host presses Start.** Every round begins with a practice of the next minigame; the round starts when
   everyone has tapped Ready (or when the host starts it).
5. After the last round: the **podium**, then the **white elephant** if it is on, and the final "thanks"
   screen with the ranking and who got what.

**Internet during play.** The phone page is served over HTTPS from Azure (phones only allow motion sensors and
the camera on secure pages), so the laptop must stay online during the game. The host picks the internet source in
the network menu and can switch at any time; the game pauses while it switches:

- **A. The laptop's own connection** (the default): home or venue Wi-Fi, or Ethernet. The same Wi-Fi adapter stays
  connected and runs the hotspot at the same time. If that Wi-Fi is on 5 GHz, phones that only support 2.4 GHz
  cannot join; the menu explains this and suggests a 2.4 GHz network.
- **B. A player's phone**: that phone turns on its own hotspot (or connects by USB) and the laptop shares its
  connection. The game guides both sides. The provider phone leaves the game Wi-Fi and uses mobile data for its
  internet. Its controls still go **directly** to the laptop over its own hotspot or USB link, with the Azure relay
  only as a fallback. (Untested with real phones; see the status section.)

Once a phone has joined, game traffic goes straight from the phone to the laptop over the hotspot (WebRTC). Azure
only introduces the two, and relays traffic for a phone that cannot connect directly. A phone on the relay keeps
trying the direct path.

**TV tips:** `Esc` opens the host menu (it also pauses a game in progress), `F11` toggles fullscreen, and `PrtSc`
copies what is on screen (host menu included) to the clipboard; the menu's Copy screen button copies just the game behind it. Switching away from the game
window (Alt-Tab) pauses the game and its music. Only one copy of the game runs per computer: starting it again
brings the running game to the front.

## Party Elephant Online

Party Elephant also runs as an **always-on online game**, so coworkers can practise and play on their own, without the
party laptop, its Wi-Fi or a room code.

**Where to play**
- **From the internet:** `https://test-officialwebsite.azurewebsites.net/PartyElephant/`, the same address as the party's
  phone page but **without** a room code. (With `?room=` it still reaches a party laptop, exactly as before.)
- **On the intranet:** `http://aiservices/PartyElephant/`.

<p align="center">
  <img src="docs/media/en/online-signin.jpg" width="260" alt="Online sign-in on the phone: the TMC sign-in card with the employee ID or email and the password, the Sign in button, the note that the password only goes to TMC's directory, and Just watch the TV view">
  <img src="docs/media/en/online-lobby.jpg" width="260" alt="The online lobby on the phone: Joining next game (You'll join at the next minigame, now playing Jingle Pop, 74 s left), this rotation's three games with Rally done and Pop on, the Watch the TV view switch, and the rotation ranking with bots and players; the admin's crown in the header">
</p>

*From the phone page against the online service stub (`web/test/online-stub.mjs`), at 390×844; the names and the
rotation are test data.*

**How a rotation runs**
- One game runs all the time and plays **all six minigames** in turn. After the last one comes the rotation's **ranking
  and podium** (about 20 s), then a new rotation starts with the scores reset. There is no gift exchange.
- **Join and leave at any time.** Leaving never pauses the game: a player who quits or loses the connection simply drops
  out of that round, and a phone whose screen goes off holds nobody up. Someone who joins (or comes back) while a minigame is on waits in the
  lobby ("You'll join at the next minigame") and plays from the next one.
- **Bots fill the seats.** When fewer people are online than the **minimum player count** (an admin setting, 8 by
  default), Easy bots make up the numbers; each human who joins takes a bot's seat at the next minigame. Bots show in
  the ranking and on the podium, but their results are not stored.
- **Short practice.** Practice ends when everyone is ready or when the **practice cap** runs out (an admin setting,
  1 minute by default). With nobody online the game waits in the lobby and starts as soon as someone joins.
- The phone's lobby shows the rotation (done, now playing, coming up), the time left in the current minigame and the
  rotation's ranking.

**Signing in**
- The phone opens on a **TMC sign-in** form: employee ID or email, and the AD password. The password only goes to TMC's
  directory to be checked; it is never stored. The phone then stays signed in (for 60 days).
- Players play under their **real names** (the directory's display name, shortened only if it is too wide), so there
  is no name box; "Not you? Sign out" switches accounts.
- The service **remembers each player**: character, kart, paint, talent, language, graphics level and whether the host
  voice is muted, on any device they sign in from, and their **play history** (every round's minigame, place and
  points).

**Phone, desktop and the TV view**
- **On a phone** you play. A switch in the lobby, **Watch the TV view**, sits you out and shows the broadcast instead;
  switch back to play from the next minigame.
- **A desktop browser** opens the **TV broadcast view** straight away, with no sign-in needed to watch: the lobby, the
  kart pick, practice, each minigame as the TV shows it (for the kart games a broadcast camera with the standings, the
  minimap and the tickers), the results, the ranking and the podium, with the hosts' captions.
- **Graphics in the TV view** are separate from the phone's and never pause the game: Auto, **Basic, Low, Standard and
  High**, plus **Ultra** on a desktop with a capable GPU (higher-resolution textures, more distant karts and effects), and
  a resolution scale. If frames run slow, the view **steps down** a level by itself and says so.
- While the browser keeps sound locked, a **Tap for sound** chip shows; any click, tap or key turns it on. On a phone the
  TV view needs **landscape**: held upright it asks you to turn the phone sideways.

**The landscape games.** Jingle Rally, Jingle Pop and Sizzle Cube use their usual phone views. Glide Academy, Trapdoor
Twirl and Bumper Bash have no TV in the room online, so the phone **redraws the TV's screen of that game in 3D, in
landscape**, with **semi-transparent controls in the bottom corners**: the stick on the left (Glide can also steer by tilting),
Shove or Dash on the right. Trapdoor's phone view tags only your own runner, so you can find yourself at a glance.

**Instant controls.** Over the internet a message takes a while to reach the server and come back, so in **all six
minigames** the phone **predicts your own movement**: your kart in Jingle Rally and Jingle Pop, your glider in Glide
Academy, your runner in Trapdoor Twirl, your ball in Bumper Bash and your pan in Sizzle Cube. It moves the moment you
steer, tilt or flick and is gently corrected by what the server says. Everyone else is **smoothed** between updates, so
they glide rather than jump.

**Sound.** Unlike the party phones (silent apart from Sizzle Cube), the online page and the TV view play sound:
- the **host commentary** voices (two zh-TW hosts by default, with captions on screen; the captions stay when the voice
  is muted);
- the TV's **music, crowd and effects** (the crowd in the TV view only), turned down while a host speaks.

The phone's settings have a mute and a volume for the host voice, the music and the effects; the TV view has a mute
button.

**Admin.** One admin runs the game from the **admin console** at `/PartyElephant/admin/` (the same TMC sign-in). An
**Admin** button (a crown) appears in the game and in the TV view for the admin only.
- **Live:** the current minigame and phase, the time left, the players with their connection, the bots and the
  rotation's standings; skip to the next minigame or reset the rotation.
- **Settings:** the minimum player count, the practice cap, the podium time, the idle wait, which minigames are in the
  rotation, the Jingle Rally laps, the host voice, the **paid AI writer** for the hosts (off by default) and the
  languages the hosts speak.
- **Players** (history, preferences, ban), **service health** (sign-in, speech, the writer, the internet route) and a
  CSV export.

![The TV broadcast view in a desktop browser: Jingle Rally with the LIVE badge, the standings tower, the minimap, the camera chip, a BIG HIT bug, the ticker and the caption of the play-by-play host, Hot-blooded Rookie, at the bottom](docs/media/en/online-tv.jpg)

*The TV broadcast view at High graphics in a desktop browser, on synthetic frames (`web/test/tv-shots.mjs`).*

![The admin console's live view: rotation 12 playing Jingle Pop with 69 s left, the minigame order, the players with ping and status (connected, late arrival, spectating, disconnected), the bots and the rotation standings, with Skip to next minigame and Reset rotation](docs/media/en/online-admin.jpg)

*The admin console against its mock (`tools/online-admin-mock.mjs`); every name is test data.*

**Hosting, briefly.** The online game is a Windows service on the intranet server aiservices, behind IIS. Internet
visitors reach it through the existing Azure app, which forwards the online traffic to the service through a tunnel.
The internals are in [docs/ONLINE_SERVICE_PLAN.md](docs/ONLINE_SERVICE_PLAN.md) and
[docs/ONLINE_CONTRACT.md](docs/ONLINE_CONTRACT.md).

## The host screen (TV)

The host controls everything from the laptop with mouse and keyboard; players only use their phones.

**Lobby**: join instructions on the left (Wi-Fi, password, address, room code), the roster of up to 36 players on
the right with their badges, the minigames and number of rounds at the bottom, and the Start button.
A chip warns when the laptop is offline.

**Warming up the graphics**: the first time a new version (or a new graphics driver) runs, the graphics driver has to
prepare each 3D effect once, which used to freeze the first minigame for a second or more at a time. While the lobby
waits for players, the game now quietly plays every minigame once out of sight (Jingle Rally's two tracks, one of them also by
night, and Jingle Pop with every car and Santa's flyover), silently and one at a time, and stops the moment a game
starts (it carries on later in the lobby). It remembers when it is done for this version, GPU and driver, so later
starts skip it. On a fresh install the lobby can still hitch now and then while it runs.

**Player badges**: each player has a coloured shape that marks them in the lists on the TV and the phones (the lobby,
the standings, the rankings and the white elephant) and on the kart minimap. The badge carries a short
**name tag** taken from the player's name instead of a seat number: a single wide character if the name has one, the
last one first (小明 → 明; an emoji, kana or Hangul counts too: 小明🐘 → 🐘), otherwise two letters from the words,
with accents dropped and camelCase or letters and digits starting a new word (Ada Lovelace → AL, Cubix → CU, MotorMo →
MM, Bot 12 → B1). No two players in a game share a tag; the seat number is used only when nothing printable is left.
The floating labels above karts and characters in the games, on the TV and on the phones, show the full name in the
player's colour by default. The **Player labels** setting can switch them to Badge + name, which shrinks to just the
badge when players crowd together; in Glide Academy and Jingle Pop that badge also shows the lives left as a dial. On
the TV, Jingle Rally and Jingle Pop labels always carry the badge, because the minimap and the arena radar mark each kart
with it; they fold to the badge alone only with Badge + name. The phones have no minimap or radar, so their Rally and
Pop labels show the name alone.

![Lobby with 36 players](docs/media/en/tv-lobby.jpg)

*Captured in a test run with hotspot control switched off, which is why the "no internet" warning shows at the top
right. Every player is a bot, so the button reads "Start demo".*

**Practice**: one column on the left shows the rules and controls of the next minigame (the rules fold away after 8 s), who is not ready yet and the Start now button; the live minigame fills the rest.

![Practice screen](docs/media/en/tv-practice.jpg)

**Host menu** (`Esc`): pause, new game, players (kick while paused, unblock kicked players, bot skill), settings, save and load, history,
network, copy the screen, and quit. Opening it during a game pauses the game. The menu fits any window size, and
"Copy screen" captures the game itself without the menu.

| Settings | Network |
|---|---|
| ![Host menu, settings tab: the Game page, with the Display & sound and Live hosts & party page tabs beside it](docs/media/en/tv-settings.jpg) | ![Host menu, network tab](docs/media/en/tv-network.jpg) |

- **Settings** (changeable at any time, also mid-game; every change is announced on the TV and recorded), on three
  pages that each fit on one screen without scrolling, with Reset to defaults beside the page tabs:
  - **Game**: minigames and number of rounds, optional time limit (abort the current game or let it finish), Jingle
    Rally options (laps, 1 to 5, **Time of day**: Random, Day, Sunset run or Night, split screen), white elephant on or off, steal limit and whether it counts per player or per gift, jump-in
    countdown, and bots (total players and skill).
  - **Display & sound**: language, fullscreen, **Player labels** (Name only or Badge + name), music, sound effects,
    live commentary and crowd noise, lowering music and sound while the hosts speak (on by default), the hotspot name and password, and **TMC
    sign-in** (off by default, see below) with the online host key.
  - **Live hosts & party**: the live hosts and their speech and model servers, clearing the player history, and the
    party setup.
- **Network**: the internet source (A or B), hotspot state, nearby Wi-Fi networks to switch to, other adapters, and
  which player's phone provides internet. *The screenshot shows made-up scan data from a test switch (`--net-wifi-demo`).*

**Pause**: shown when the host pauses, when the game window loses focus, or when a playing phone disconnects or
leaves the page. It lists who the game is waiting for, with Kick buttons. While a minigame is being played, resuming runs a 3-2-1 countdown;
other screens carry on at once.

![Pause screen](docs/media/en/tv-pause.jpg)

When a player opens the settings on their phone during a minigame, the pause screen says **"Waiting for …"** with
that player's avatar, the time until the game resumes by itself, and a "Don't wait" button for the host. The music
turns down while the game is paused.

![Pause while a player is in their phone settings](docs/media/en/tv-wait.jpg)

**Adjusting graphics during a pause (kart games)**: while a Jingle Rally or Jingle Pop round (practice included) is
paused for any reason, every player may open the settings and change **Graphics** or **Resolution**. Just opening the
settings adds no wait, but whoever changes one of them must press **Ready**: after closing the settings they see the
frozen race with the new look and a Ready card over it ("How does it look?", Change again, Ready; the settings sheet
offers Ready too). The game resumes only when every other reason is gone and everyone who changed their graphics is
ready, or at the latest **one minute after the first graphics change of that pause** (later changes in the same pause
no longer hold the game). The TV lists who is still adjusting with "Not ready yet" and the time left; the other phones
say "Waiting for … to finish adjusting their graphics" with the same countdown. The host's Resume ends the host's own
pause but not these adjustments, and nobody can skip them; a phone that disconnects drops its hold (the disconnect
then pauses the game as usual) and bots never hold. Outside a pause a graphics change applies at once as before; if a
player's own settings sheet is what paused the game and they change the graphics, the same Ready rule applies.

**Victory moment**: when a minigame ends, the TV stays on it for about 4 s while the winners cheer (or taunt) to
the camera and the losers nearby grieve. In Glide Academy the camera swings round to the front of the winners.

![Victory moment: Rivet wins Glide Academy and cheers to the camera from her paper plane](docs/media/tv-finale.jpg)

**Round results and ranking**: placements and points earned, then the running total re-sorts with arrows for who
moved up or down. Characters cheer, clap or slump. After the last round the screen is titled "Final ranking" and
its button reads "To the podium". With the live hosts on, the two hosts trade a quick exchange here (the round's
winner, then the standings: a lead change, a climber, a close race) that always ends before the countdown. The crowd
stays silent on this screen.

![Round results](docs/media/en/tv-results.jpg)

**Podium**: a 3D snowy island with the top three on gift-box steps, revealed one by one. The winner does a
victory dance, and the last place cries comically. With the live hosts on, the podium waits for each reveal's
build-up line; then one host reacts with the player's name and a stat (rounds won, a comeback, their best play or
their points), and the hosts banter and celebrate at the end.

![Podium](docs/media/en/tv-podium.jpg)

**Live hosts** (optional, host menu › Live hosts & party): two hosts commentate the whole party, every minigame
included. They pace it like a real broadcast: only the big moments are called (the start, a lead change, a big crash,
a fall or knock-out, the last lap, the winner, a great play), routine events are summed up now and then, there are
real silences, quiet stretches are filled with banter between the two of them (a tip asked and answered, a joke,
chat about the game or the standings), and they take even turns, the other host answering.

## The phone controller

The controller is a web page with nothing to install. It remembers the player (name, character, language, sound
and vibration settings) and recognises them when they reconnect, even at the next party.

<p align="center">
  <img src="docs/media/en/phone-join.jpg" width="260" alt="Join: name and character">
  <img src="docs/media/en/phone-lobby.jpg" width="260" alt="Lobby on the phone">
  <img src="docs/media/en/phone-rules.jpg" width="260" alt="Rules of the next minigame">
</p>

- **Join**: type a name and pick one of 72 characters, filtered by
  male/female and cute/cool/evil. Characters held by another player are greyed out with the owner's name. Until the
  game starts, you can rename yourself or pick another character. The phone tells you at once if a name is taken.
  Names are limited by width, not by a character count: about 4 Chinese characters or 10 letters. A small meter
  under the field shows the room left ("Room for 5 more letters"). Long names shrink to fit on the TV and phones.
- **TMC sign-in** (optional, off by default; host menu › Settings › Display & sound): phones sign in with a TMC
  account (employee ID or email and the AD password) instead of typing a name. Players then play under their real
  names, their character, kart, paint and talent from Party Elephant Online are preset, their round results go into
  their online history, and the live hosts can talk about their online record. The password is only checked by TMC's
  directory through the online service and never kept. Players who joined before the switch are never locked out. If
  phones cannot sign in (the service unreachable, the host key missing or refused), the TV says so and offers to turn
  TMC sign-in off, and the waiting phones then join with a typed name. Details: [docs/TMC_LAPTOP_MODE.md](docs/TMC_LAPTOP_MODE.md).
- **Sign-in popup**: if the popup cannot use the motion sensors or the camera (iPhone), the phone offers to continue
  in the real browser as the same player. If that hand-off is lost, the player picks themselves from a "That's me"
  list.
- **Settings**: language, sound volume, vibration on/off, graphics quality, and quit (with a confirmation). The
  sheet scrolls to its end on a phone held sideways and keeps clear of Android's navigation bar.
- **Sound**: the phone stays silent apart from Sizzle Cube, where it plays the sizzle of your own pan; music, sound
  effects and the hosts all come from the TV.

**Controls**: each minigame uses one of five control schemes. The phone shows the rules and a Ready button during
practice. When a game needs motion, the phone asks for motion permission and calibrates while you hold it
comfortably. The stick and tilt controllers of Glide Academy, Trapdoor Twirl and Bumper Bash also lay out **in
landscape** when the phone is held sideways (even with the rotation lock on, the screen turns from the motion sensors);
Sizzle Cube's pan is always held upright. The kart games are played sideways only: a phone held upright gets a
**"Turn your phone sideways"** prompt instead of a squeezed layout, and the kart waits (no gas, steering or items) until
it is turned.

<p align="center">
  <img src="docs/media/en/phone-pan.jpg" width="200" alt="Sizzle Cube: the phone's live 3D pan, cube and avatar with the FLIP cue">
  <img src="docs/media/en/phone-tilt.jpg" width="200" alt="Glide Academy: the Tilt | Stick toggle">
  <img src="docs/media/en/phone-stick.jpg" width="200" alt="Trapdoor Twirl: stick and the Shove button cooling down">
  <img src="docs/media/en/phone-dash.jpg" width="200" alt="Bumper Bash: stick and a half-charged dash">
</p>

| Scheme | Used&nbsp;by | How |
|---|---|---|
| Pan&nbsp;+&nbsp;flick | Sizzle&nbsp;Cube | Hold the phone flat like a frying pan. The phone shows **your own TV cell live in 3D**: the same steel pan, hot oil, steak cube and your character, the pan tilting and the cube tumbling in step with the TV, each face going from raw to a golden crust to charred, and your character cheering, fretting or sulking. It also **plays the sizzle itself**: a sizzle while a face cooks and a crackle when it burns. When the face is done the phone shows FLIP (and buzzes on Android); flick up to flip the cube. Without motion sensors: swipe up. Phones without 3D (WebGL) show a simple cube instead. |
| Tilt&nbsp;/&nbsp;Stick | Glide&nbsp;Academy | Each player picks one (in the rules, or with the toggle during practice; the phone remembers it): **Tilt** the phone to steer, or use an on-screen **Stick**. Without motion sensors the phone switches to Stick automatically. Both steer the same way in the game. |
| Stick&nbsp;+&nbsp;shove | Trapdoor&nbsp;Twirl | A floating on-screen stick (touch anywhere and drag) and a **Shove** button: a quick push on the nearest player, with a 2 s cooldown ring. |
| Stick&nbsp;+&nbsp;charge&nbsp;dash | Bumper&nbsp;Bash | Stick to roll. **Hold** Dash to charge (the ring fills, FULL after 1 s; you roll slower meanwhile) and **release** to launch; a bigger charge hits harder and cools down longer. When a hit pops your ball into the air, the phone shows **Airborne!** and the controls rest until you land. |
| Drive | Jingle&nbsp;Rally, Jingle&nbsp;Pop | Hold the phone sideways like a steering wheel (either way round) and **turn** it to steer; the picture turns back by the same angle, so its horizon stays level with the real one (the place, buttons and other HUD stay put). The wheel reaches full lock at **25°** of tilt (Steering sensitivity: Relaxed 35°, Normal 25°, Sharp 20°). Hold the right half of the screen for gas and the left half to brake (reverse from a standstill). Hold both while turning to **drift**: the sparks go blue, gold, then red, and letting go of the brake shoots you out with a boost. The right thumb stays on the gas, so the two unnumbered **item slots** sit in the **top-left** corner, under the left thumb: tap a slot to use that item. Both games have a smaller **Talent** button beside them, showing the talent picked before practice: dimmed while it recharges, its ring filling like a dial, usable again when the ring is full. The place, the lap (Pop: the balloons and status chips) and the settings gear are top right. Phones without motion sensors steer by sliding the right thumb instead. |

<p align="center">
  <img src="docs/media/en/phone-glide-pick.jpg" width="240" alt="Glide Academy rules: choose Tilt or Stick">
  <img src="docs/media/en/phone-airborne.jpg" width="240" alt="Bumper Bash: Airborne! after a pop-up">
</p>

**Kart games on the phone**: the phone draws its own **3D chase view** behind your kart, with the track, the scenery,
the nearest rivals and Santa's sleigh overhead (the giant Santa and the other landmarks stand clear of the road,
so you never drive into one), and it predicts your kart's movement so steering feels immediate even
over Wi-Fi. After the screen was off (or the browser in the background), the kart picks up from the server's position
and drives on normally. The HUD shows your place, lap or balloons, speed and the boost meter, your two item slots and your talent,
all with the same 3D-rendered icons as the TV. In Jingle Rally the phone draws the items, the critters and the loose
props in step with the TV, and on High and Standard the scenery is textured: the TV's rolling terrain with mountains,
a sky for the time of day and the roadside props. Jingle Pop's arena is textured as well on High, Standard and Low
(lighter copies of the TV's models, the same ground textures, a panorama of the TV's backdrop, the gingerbread
house on the hill). In Jingle Rally the phone shows the TV's turbo plume in the colour of its source; in both games
the items move as on the TV (the robin's and the owl's wings beat, the jack-in-the-box springs up and bobs, the
Golden Bell swings, the prank present hops and wiggles) and the karts cast soft round shadows. In Jingle Pop it also shows status chips (shield, mirror, holly,
invulnerable), the closing-zone timer, and banners for item hits,
the blizzard and Santa's presents. When you are knocked
out you keep playing as a gremlin. After the race the phone follows the winner's victory lap. On every graphics level
but Basic each kart carries its player's real avatar, with hair, face and hat, posed holding the wheel. Low draws
simpler, untextured cars and lighter avatars that keep their faces, and on High and Standard distant rivals use those
Low models too. Basic draws boxy karts with blob drivers.

<p align="center">
  <img src="docs/media/en/phone-rally.jpg" width="420" alt="Jingle Rally on the phone at High graphics, in a real race: the own kart in a brick tunnel over a red slow strip, a rival in a blue car alongside and more ahead with name labels; top left the two item slots (Eggnog Slick, Cocoa Turbo) and the Ice Rink talent with their 3D icons, top right the place 10/12, the lap and the settings gear">
  <img src="docs/media/en/phone-pop.jpg" width="420" alt="Jingle Pop on the phone at High graphics, in a real match: the own kart with its Triple Snowball orbit by the Christmas tree and its carousel, gift boxes glowing on the floor, rivals with name labels, the Last balloon! banner; top left the two item slots (Triple Snowball, Present Bomb) and the Group Hug talent with the clock and the zone timer under them, top right the balloons, the place, the gear and the Snowballs status chip">
</p>

In Jingle Rally the phone draws the same critters and items as the TV (from the phone test pages in `web/test/`):

| A penguin parade crossing the road | Bauble Shield and Snowball Trio |
|---|---|
| ![The phone's chase view: five penguins in red hats crossing the road ahead of the kart](docs/media/phone-rally-critter.jpg) | ![The phone's chase view: the own kart inside the blue bauble shield with snowballs orbiting it, and the two item slots top left](docs/media/phone-rally-item-shield.jpg) |

**Graphics and settings in the kart games**: the gear button opens the settings sheet with the driving options
(steering sensitivity, auto-accelerate, touch steering) on top. **Graphics** can be Auto, High, Standard, Low or
Basic. Auto picks a level from a short benchmark, lands on Low on a weak or slow phone, and steps down to Low if the
phone cannot keep up while playing. It never picks Basic: that is only a manual choice, or what a phone without WebGL 2
gets. A change applies at once, without reloading (while the game is paused it holds the game until you press Ready, see "Adjusting graphics during a pause" above). Opening the settings while a minigame is running (in any game, not only the kart games) **pauses the game for everyone**: the phone says so and offers
"Back to the game", the game resumes by itself after 60 s, and the others can choose not to wait after 15 s. The TV
shows who it is waiting for (see the pause screen above), and phones and TV count down 3-2-1 when play resumes. The
countdowns between rounds tick on the phone too ("Next round in 14 s" counts down instead of standing still).

<p align="center">
  <img src="docs/media/en/phone-settings.jpg" width="420" alt="Settings sheet during a race: the game is paused for everyone, Back to the game, driving settings">
  <img src="docs/media/en/phone-graphics.jpg" width="420" alt="Graphics setting: Auto, High, Standard, Low, Basic, with Your choice: High">
</p>

*The kart screenshots come from the real phone page in a headless browser at 844×390 (landscape), racing against 11
bots on a local development server (a scripted driver at the wheel), with High graphics (1024 px textures) and Native
resolution at 2x pixel density.*

Item effects on the phone, from the Jingle Pop item harness (`web/test/pop-items-shots.mjs`) in the outdoor arena on High:

| Snowball orbit | Cocoa Turbo boost |
|---|---|
| ![Three snowballs circling a kart, with the textured Christmas tree and a brick cottage behind](docs/media/phone-item-snowball.jpg) | ![A kart with the orange Cocoa Turbo flame behind it, a rival beside it and gift walls behind](docs/media/phone-item-boost.jpg) |
| **Bauble Shield** | **Holly Wreath** |
| ![A blue bauble shield bubble around a kart, with snowballs orbiting](docs/media/phone-item-shield.jpg) | ![The green holly wreath ring on the ground around a kart](docs/media/phone-item-wreath.jpg) |

**Vibration** adds feel on Android (Chrome, Edge, Samsung Internet, Firefox): a soft rumble while a face cooks, a
strong buzz to flip, a tick when a dash is fully charged and a kick scaled by its power, bumps scaled by collision
force, a jolt when you get shoved, a tick for each of the last seconds while you stand on a trapdoor, and "your turn"
and "your gift was stolen" in the white elephant. **iPhone browsers have no vibration API**:
there, game events use a screen flash instead, and on iOS 18+ on-screen buttons give a light system tick
when pressed. Vibration can be turned off per phone.

**White elephant on the phone**: your turn (unwrap or steal), the jump-in button with its countdown ring, a camera
sheet to photograph the gift, a gallery of every unwrapped gift with pinch zoom, a steal picker that explains why a
gift is locked, and a "your gift was stolen!" moment. Any phone can take the photo for the player whose turn it is.

<p align="center">
  <img src="docs/media/en/phone-we-jump.jpg" width="200" alt="Jump-in countdown on the phone">
  <img src="docs/media/en/phone-we-turn.jpg" width="200" alt="Your turn: unwrap or steal">
  <img src="docs/media/en/phone-camera.jpg" width="200" alt="Camera sheet">
  <img src="docs/media/en/phone-we-pick.jpg" width="200" alt="Choosing a gift to steal">
</p>
<p align="center">
  <img src="docs/media/en/phone-we-stolen.jpg" width="200" alt="Your gift was stolen">
  <img src="docs/media/en/phone-we-gallery.jpg" width="200" alt="Gift gallery">
  <img src="docs/media/en/phone-viewer.jpg" width="200" alt="Zoomed gift photo">
</p>

*Phone screenshots come from the real phone page in a headless browser at 390×844. The camera picture is a test
video. Because a desktop browser has no motion sensors, the fallback controls are shown, and the connection badge
reads "Relay".*

## The six minigames

Every minigame supports 1–36 players. Each one has its own music, sound, camera and character reactions, and is
practised before it counts. Every minigame, the two kart games Jingle Rally and Jingle Pop included, is on by default; the
host can switch off any of them in the host menu's settings.

### Sizzle Cube 滋滋骰子牛

![Sizzle Cube with 36 players](docs/media/en/mg-sizzle.jpg)

Hold your phone like a frying pan with a steak cube in it. The face resting on the pan cooks; when it is done (the
sizzle from your phone dies down and it buzzes), **flick up to flip** the cube onto a new face. The cube is a real
tumbling physics block: tilt the phone and the pan tilts with it (the cube slides in the oil); a flick throws the cube
over away from the side you tipped down (toward you when the pan is level), and it lands on whatever face physics
decides. Flick too hard (or hard with the pan well tipped) and the cube flies out of the pan, and you start over
with a new one. The round runs **until everyone has cooked all six
faces** (or 3 minutes pass; once only one cook is left, at most 10 seconds more), and players **rank in the order they finish**. Anyone unfinished at the 3-minute mark
ranks below every finisher, by faces cooked. The TV splits into one first-person cell per player, from 1×1 up to
6×6, each with your character standing beside the stove and reacting. A finished cell shows **DONE** and your
finishing place. Your phone draws the same cell live (pan, cube and your character). The sizzle sound comes from the
phones, not the TV.

- **Your own pan answers at once.** The phone runs the pan's physics itself (the same simulation as the server, line for
  line) on your own tilts and flicks: the pan tilts, and the cube is tossed, flies and lands on the very next frame,
  then is gently corrected by what the server says. Cooking, a finished face and a lost cube still come from the
  server. This works on the party Wi-Fi and online alike.
- **Watch the others once you are done.** When you have cooked all six faces (or are out of the round), the phone switches
  to a **split screen of the players still cooking**: 2–4 live pans in portrait and 4–6 in landscape, depending on the
  graphics level, each with the cook's name, colour tag and six-dot progress. The leaders are always shown, the others
  take turns, and each cell stays with its player until they finish. A banner on top says **Finished: place N!** and
  how many are still cooking. The split screen is silent: you never hear the others' pans. It works in laptop mode
  (party) and online.

<p align="center">
  <img src="docs/media/en/phone-sizzle-watch.jpg" width="240" alt="Sizzle Cube on the phone after finishing: the Finished: place 2! banner with 5 still cooking, and a 2x2 split screen of the cooks still at it, each a live pan with the cube, the character beside the stove, the name and six progress dots">
</p>

*The watch view on a phone held upright (390×844), from `web/test/sizzle-watch-test.mjs`; the names are test data.*

### Glide Academy 滑翔學園

![Glide Academy: six gliders flying down the candy-ring tunnel, each with its name tag](docs/media/en/mg-glide.jpg)

All gliders fly together down one tunnel, seen from behind. **Steer** through the gaps in swarms of obstacles,
using Tilt or Stick, whichever each player picked on their phone. Later in the run, moving obstacles appear: sliding and bobbing gaps, orbits, spinning walls, spirals,
pendulums, pincers and giant ornaments that chase the flock. Every pattern is telegraphed with paths and glowing
targets, and a reachable gap always exists. **Three hits and you are out.** There is no time limit: speed, density
and the narrowing tunnel keep rising until one glider is left. Gliders knocked out by the same obstacle at the same
instant tie. Each new obstacle pattern is announced with a banner (they queue up, so none is missed), and
obstacles fade away once they have passed the flock. A glider that is knocked out tumbles away like a crumpled
paper plane, sometimes flinging its pilot off, and turns see-through as it falls toward the camera.

### Trapdoor Twirl 陷阱轉轉樂

![Trapdoor Twirl at a drop](docs/media/en/mg-trapdoor.jpg)

A ring-shaped floor around a Christmas tree, with a danger zone sweeping round it like a roulette wheel. It starts
each go spinning fast, slows down and **stops exactly when the countdown reaches zero**. Read where it will stop
and get clear in time: whoever stands on it then **drops through**. Each trapped quarter opens as a pair of
**hinged double doors** that swing down to meet at the centre seam. Open doors are real holes. Anyone caught on a
tilting door slides toward the seam and falls, and doors closing again can fling a player into the air. There are
six goes, each spinning faster: goes 1–2 open one quarter, goes 3–4 two opposite quarters, and goes 5–6 three
quarters, leaving a single safe quarter. Everyone still standing after go 6 ties for first; the rest rank by the go
they fell in (everyone who drops in the same go ties). Controls: the on-screen stick, plus a **Shove** button that
makes a neighbour stagger and knocks them about two metres, enough to bump them onto the stopping zone or an open door. It has a 2 s
cooldown, and the bots use it too.

### Bumper Bash 碰碰大亂鬥

![Bumper Bash: a ball popped into the air while another splashes into the water](docs/media/en/mg-bumper.jpg)

Everyone rolls around a frozen pond inside a bumper ball. **Bump the others off and stay on yourself.**
- **Charge-up dash:** hold Dash to build power (a growing glow on the TV, a ring on the phone) and release to
  launch. A quick tap is a small nudge; a full one-second charge is a big hit, but you roll slower while charging.
- **Pop-ups:** the balls really spin, and contact friction can **pop a ball into the air** on a hard hit, especially
  one rolling into a charged striker. An airborne ball flies in an arc it can't steer, often over the rim with a
  "WHEE!", and lands with a bounce.
- **Shrinking ice:** the outer band cracks, glows and breaks off, and the candy rim posts topple into the lake one by
  one. Knocked-out balls splash into the water and float away, or land in the snow on the shore. By 110 s the ice
  has run out completely, so the endgame duels always produce a winner.

Players rank in reverse order of falling off.

### Jingle Rally 叮噹飆車

![Jingle Rally on Santa's Workshop Run: the director's wide shot of the pack, a kart spinning out in an eggnog slick, another with a boost plume, the item ticker with its 3D icons, the standings tower, the minimap of tagged badges and the inset](docs/media/en/rally-race.jpg)

A 3D kart race for up to 36 players, one to five laps (three by default) of **Santa's Workshop Run** or **Toyland
Circuit**, by day, by night or as a sunset run, sometimes mirrored. There are six festive cars with different speed, acceleration,
grip, weight and drift (every player picks one before practice, see "Kart pick and talents" below; the bots have their own), each driven by the player's
own character, who leans into the turns and cheers or sulks with the race. Drift through
corners for a boost, take the boost pads and the jumps, and stay on the road: there are no guard rails and the snowy verge
is slow. Where the scenery beyond the verge shows open land, the land is **drivable** too, as slow as the verge (not at
tunnels, bridges, frozen shores or the inside of bends). Past that land, or into a ravine, an elf picks the kart up
where it is and carries it straight back to the road, with no fall through the snow first. Whoever finishes first starts
a 30-second countdown for everyone else, and once **everyone but one** has finished, the race ends **10 seconds** later at
most (the TV's finish countdown shows it); the last kart is then placed by the distance it covered. The grid is the reverse of the overall ranking, so the last-placed player
starts on pole.

The karts run at the original, calmer pace. <!-- TODO(rally-pace): race length at the original pace (Santa's Workshop Run, 3 laps, items and talents on: the winners and the whole field for Easy, Normal, Hard and Expert) and the class balance. -->

**Boost strips and item rows.** Green boost strips and red slow strips cover 35–45 % of the road on Santa's Workshop
Run, so picking a line is part of the race. The item boxes stand in rows of five or six across the road and come back
1 second after a kart takes one; the gift boxes built into the track come back after 1 second too.

- **Off-road shortcut trails.** Santa's Workshop Run forks three times onto an unpaved trail: a **frozen creek** bed
  that runs into an ice cave, a **snowmobile track** with marker poles out to a jetty jump, and a rutted **dirt track**
  through a timber-propped rock tunnel. They are shorter but rougher, and the bots take them by their appetite for
  risk.

| Frozen creek into the ice cave | Snowmobile track | Dirt track and rock tunnel |
|---|---|---|
| ![A kart on the frozen creek trail, heading into the ice cave](docs/media/en/rally-trail-creek.jpg) | ![A kart flying off the jetty jump at the end of the snowmobile trail](docs/media/en/rally-trail-snowmobile.jpg) | ![A kart on the dirt trail racing through the timber-propped rock tunnel, kicking up snow](docs/media/en/rally-trail-dirt.jpg) |

- **The road itself.** Patches of ice and snow have natural, ragged edges instead of painted rectangles, and there is
  always a clear lane of plain road beside them. Boost pads glow with slow chevrons and never cover the full width of
  the road. Tunnels run under real hills behind thick stone portals.
- **A solid world.** Trees, lamp posts, snowmen and presents by the road are solid, and the swinging arms and spinning
  blades shove a kart aside. Karts are rigid bodies that bump and shove without damage; their bodies squat and bob on
  the suspension after a jump or a hit, a hard T-bone can roll a light car over, and the exhaust is a short, subtle
  flame. Gift and item boxes sit on the road; they vanish when a kart takes one and pop back a second later.
- **Things you can shove.** The fallen log on the dirt trail, the field stones and the single presents by the road
  are loose bodies with their own weight: a kart barges a light present away, shoulders a stone aside and rolls the
  heavy log (losing speed by how much heavier it is), and items and critters push them too. A prop left on the road
  goes back to its spot within a few seconds, so a lane is never blocked for long.
- **Critter Country.** Santa's Workshop Run is longer: seven new sections (Sleigh Bell Straight, Penguin Point,
  Snowman Sweep, Yeti Ridge, Toy Soldier Parade, Elf Workshop and Last Light Hairpin) bring long straights, hairpins,
  S-bends and a ridge climb, and seven critters on their own timing: a **reindeer herd** crossing the road, a waddling
  **penguin parade**, a **snowman** bowling snowballs, a **yeti** whose roar slides snow across half the road, a giant
  **bauble** swinging under a candy-cane gate, **toy soldiers** marching over at the drum roll and an **elf** lobbing
  presents. There are no warning signs: you read the critters themselves (the herd gathering, the snowman's wind-up,
  the yeti rearing up). They are rigged, textured models that walk, wind up and react, and they are real bodies: a
  kart, an item or another critter knocks them about by weight, and they tumble with a comic hit reaction (hats and
  rifles fly off, the snowman loses his head, the elf's present its lid, with dizzy stars, feathers and confetti)
  before they pick themselves up and walk back to their route. The snowman, the elf and the yeti stand their ground
  as solid bodies: the snowman (six karts' weight) and the yeti (eight) throw a kart back or turn it round them, though
  a hard hit still knocks the snowman's head off, and a kart bowls the light elf flat. The bauble gate's posts, the
  yeti's boulder and the elf's present pile are solid too, so nothing a kart can reach is a ghost. Running
  into a reindeer, a penguin or a toy soldier spins the kart, and the yeti's snow slows it. Bots dodge them, worse the lower their skill, and the phone
  shows them in step with the TV.

| A kart shoves the fallen log | Reindeer knocked aside | Toy soldiers bowled over |
|---|---|---|
| ![A green kart shoulders the fallen log on the dirt trail, turning it on the snow](docs/media/rally-log.jpg) | ![A kart ploughs into the reindeer herd: one reindeer is knocked aside with dizzy stars and a shock ring on the road, the rest of the herd still crossing](docs/media/rally-critter-reindeer.jpg) | ![Toy soldiers after a kart went through the parade: two tumble across the road, their bearskin hats and rifles flying, while three others march on](docs/media/rally-critter-soldiers.jpg) |
- **Santa's flyover.** Two or three times a race Santa's sleigh flies over the track, the reindeer following one
  another round the turns like a real team, and drops presents on the road ahead; whoever picks one up gets a boost.
- **Sunset run.** Besides plain day and night races, the light can follow the race distance evenly, whatever the number
  of laps: the start is a sunny afternoon, half distance is the golden hour (a low orange sun, long shadows, a pink sky,
  warm haze), and by about three quarters the sun is down, the stars are out, and the lamps, lanterns and kart headlights
  are on, so the last quarter is a night race. The hosts call it when the lights come on. At night each kart's headlights throw two soft beams in a V
  that lie on the road ahead, over crests, dips, banking and the snow past a bend, and fade out before the edges.
  The light follows the leader and never goes back. The host
  setting **Time of day** picks Random (the default: day, sunset run or night with equal odds), Day, Sunset run or Night.
- **Talents.** Every kart has the talent its player picked before practice (see "Kart pick and talents"
  below): a turbo that shoves, a hug that swerves rivals into each other, an ice patch, a tow hook with a slingshot, a
  soot cloud, or a swap with the kart ahead. The talent button sits beside the two item slots (items below). A surprise
  gift box built into the track (not an item box) gives an instant surprise (a boost, a spin or a sticky slowdown).
- **Victory lap.** When the race is decided the winner drives on for a victory lap: the TV opens on the driver's face,
  swings around the passing car, then the director moves on before the results.
- **Items.** Rows of gift boxes across the road hand out one of 18 items into the two slots (the slot spins like a
  roulette for a second first). What you get depends on your place: the leader gets mostly defence and traps, the
  back of the field the big catch-up items, and the Snow Owl, which hunts the leader, is rare and never goes to the top
  four. A hit spins a kart out or slows it, then it is safe from items for a little over a second; a kart in the air,
  or about to take a jump, is only slowed so nobody is knocked into a ravine. Bots use their items too. All 18 are in the table under "Kart pick and talents" below.
  Every item, kart effect and talent is a textured 3D model (the snowballs, the curling stone, the robin and the owl,
  the bauble shield, the golden bell...), and the gift boxes are real cartons standing on the road. **Boosts show**:
  a turbo plume from the tailpipe in the colour of its source (lime for a strip, blue, gold or scarlet for the drift
  tiers, caramel with steam for Cocoa Turbo, pink for Sugar Rush), a flash and shock ring as it kicks in, sparks, wind
  streaks and snow spray; the split-screen chase cameras punch their field of view and show speed lines, and the
  phone shows the speed lines too.

| Bauble Shield | Snowball Trio | Prank Present | Jack-in-the-Box |
|---|---|---|---|
| ![A kart inside the bauble shield, a glass bubble with snowflakes](docs/media/rally-item-shield.jpg) | ![Three snowballs orbiting a kart](docs/media/rally-item-orbit.jpg) | ![The Prank Present on the road: a fake gift box with a wicked grin](docs/media/rally-item-prank.jpg) | ![The Jack-in-the-Box trap sprung on the road inside a tunnel](docs/media/rally-item-jack.jpg) |

*Item close-ups from the TV's item showcase (`--rally-itemshots`), cropped.*

| Ice patch with a natural edge | Tunnel portal under a hill |
|---|---|
| ![A kart beside an ice patch with a ragged natural edge, with a clear lane of road next to it](docs/media/en/rally-ice.jpg) | ![Karts racing past a thick tunnel portal with a wreath, garlands and lanterns under a snowy hill](docs/media/en/rally-tunnel.jpg) |

| Santa's sleigh team over the track | The winner's face cam |
|---|---|
| ![Santa's sleigh and reindeer flying over the track as a chain past the star of the giant Christmas tree, with "Ho ho ho! Santa drops presents on the track!" in the ticker](docs/media/en/rally-santa.jpg) | ![Victory lap: the camera faces the winner in the car under the finish arch, right after the line](docs/media/en/rally-victory.jpg) |

![A night race under the aurora: the headlights throw their beams on the road ahead of a kart, past a red slow strip](docs/media/en/rally-night.jpg)

*At night the headlights lie on the road as two soft beams in a V.*

![Toyland Circuit: a replay of a direct hit on Tin Can as Signal takes the lead, a boost pad, the LEAD CHANGE lower third and the live race in the corner inset](docs/media/en/rally-toyland.jpg)

*Toyland Circuit, in a replay: a direct hit on Tin Can just as Signal takes the lead, a boost pad with its chevrons, and the live race in the corner inset.*

With one to four human players (and the setting on), the TV splits into a chase camera per player instead of the
broadcast.

### Jingle Pop 叮噹爆爆樂

![Jingle Pop: the chase cam on karts with their balloons by the train track, item boxes and a boost strip; on the left the balloon list, which is the ranking, with the gremlins at the bottom; on the right the snow-globe radar with every driver's initials badge](docs/media/en/pop-battle.jpg)

A balloon battle on the same karts, in an outdoor winter arena late on a winter afternoon: a hill with ramps crowned
by a **gingerbread house** (a round gingerbread cottage built into the crest, with piped icing, sugar-glass windows,
a candy-cane doorway and a smoking chimney; karts drive on its roof), ice
patches, a turning **carousel** round a giant Christmas tree, a **train** circling on its track, gift stacks, snowmen
and cottages, with snowy peaks and a lit village beyond. The arena grows with the number of players (three rings for
up to 8, 20 and 36; the gingerbread house's roof is part of the arena from nine players up). Every kart carries **three
balloons** (four at most).

![The gingerbread house on Pop's hill: a round gingerbread cottage set into the snowy crest, with lit sugar-glass windows, piped icing, a candy-cane doorway, a chimney and an item box on its iced roof; the train passes on the left](docs/media/pop-house.jpg)

*The gingerbread house on the hill, from the arena review scene (no karts).*

- **Throwing is how you pop.** The most common item is a single **Snowball**: about a third of all gift boxes. Tap
  it to throw it forward (hold the brake to throw it backward at a chaser); a light aim assist bends it toward a
  rival just off your line, and it can bounce once off a wall.
- **Stealing.** Some boosts give your kart the **ram flag** for a moment: Cocoa Turbo, Triple Cocoa, the strongest
  drift boost and the Sugar Rush talent. Hit a rival while it is on, closing faster than about 3.5 m/s (12 km/h),
  and you **steal** a balloon: they lose one and you gain one (up to four). Landing on a kart from above (a
  **stomp**) steals the same way. A Tow Hook that reels a rival into you counts as a ram too, at any speed. Plain
  bumps pop and steal nothing.
- **Gremlins.** A player who loses the last balloon comes back as a small, fast wind-up **gremlin** that bursts a
  balloon of whoever it touches, until a ram, an item or a holly wreath stops it.

**How balloons are popped**

- **Throwing**, the everyday way: the Snowball, and the three balls of the Triple Snowball.
- **Ramming with the ram flag** (a steal) and **stomping** from above (a steal).
- **Items that pop:** the Snowball, the homing Robin, the Snow Cannon's heavy ball, the rolling Fruitcake, the Present
  Bomb's blast, the Jack-in-the-Box trap, the Firecrackers' string, and touching someone wearing the Holly Wreath.
- **Gremlins** that touch you.
- **The arena:** the spinning blade arms, the nutcracker's swinging arm, the presses, the falling icicles and the cannon
  balls.
- **Falling off** the arena and **staying outside the closing zone** (the rising hot cocoa). These two ignore
  invulnerability and every guard.
- **What does not pop:** plain slow bumps, the train (it shoves and can roll you, but never pops), and the Eggnog Slick
  (it only spins you out).
- **What protects you:** the orbiting balls of the Triple Snowball (each blocks one hit), the Bauble Shield (one hit),
  the Mirror Star (sends thrown and fired attacks back) and the Spare Balloon (an extra balloon if you finish blowing it
  up). After any pop you blink for 1.5 s and cannot be hit.

**Items.** Gift boxes stand in short rows across the main lanes and come back 2 seconds after they are taken. A kart
takes a box only when its body touches it, and always breaks it: with both slots full it gets nothing, but the karts
behind lose the box for 2 seconds too. A box fills one of two item slots; what you get depends on how many balloons you have: karts that are ahead get more
attacking items, karts down to their last balloon get more defence and comeback items.

| Item | What it does | Who tends to get it |
|---|---|---|
| Snowball | One throw: forward, or backward while braking. Bounces once off a wall, pops what it hits | Everyone: about a third of all boxes |
| Cocoa Turbo | A 1.2 s boost with the ram flag | Leaders, a bit more |
| Triple Cocoa | Three short boosts with the ram flag | Karts that are behind |
| Triple Snowball | Three snowballs circle your kart, each blocks one hit; tap to throw one | Leaders (rare on the last balloon) |
| Robin | A bird that homes in on the rival ahead; a hop dodges it | Karts that are behind |
| Present Bomb | Dropped behind you; goes off after 2 s or when driven over | Everyone, about equally |
| Eggnog Slick | A puddle behind you that spins karts out (no pop) | Leaders, a bit more |
| Fruitcake | Rolls ahead and pops whoever it runs into | Leaders, a bit more |
| Bauble Shield | Blocks the next hit (8 s) | Mostly karts on their last balloon |
| Mirror Star | Sends thrown and fired attacks back to the sender (6 s) | Mostly karts on their last balloon |
| Jack-in-the-Box | A trap behind you that springs on the next kart | Everyone, a little more when behind |
| Holly Wreath | Anyone who touches you pops (6 s) | Karts that are behind |
| Spare Balloon | Blow up an extra balloon (3 s, slower while you do) | Only karts with one or two balloons |
| Firecrackers | A string of firecrackers ahead that goes off a moment later | Everyone, a little less for leaders |
| Mistletoe Magnet | Pulls in gift boxes around you (8 s) | Everyone, a little more when behind |
| Wind-Up Key | Winds every gremlin down for 4 s | Only while a gremlin is out |
| Snow Cannon | Three fast, heavy shots straight ahead | Karts that are behind |

Each kart also has a **talent** (see "Kart pick and talents" below).

**Seeing what happened.** Every item, guard and talent piece is a textured 3D model (the snowball, the robin, the
present bomb, the fruitcake, the firecrackers, the jack-in-the-box, the eggnog bottle, the bauble shield, the mirror
star...), and the debris is rendered from Blender models too, on the TV and on the phones. The eggnog bottle, and an
unarmed present bomb or jack-in-the-box, can be shoved about by karts and snowballs.
When a kart uses an item or a talent, its name pops up over the kart in the item's colour.
A hit flashes the kart white, squashes it flat for a moment and throws the item's own debris (robin feathers, gift
paper, fruitcake crumbs, eggnog, firecracker sparks, cannon snow) over a shock ring on the ground. Guards answer in
kind: an orbiting snowball bursts, the Bauble Shield shatters into glass and the Mirror Star flashes and sends a line
of sparkle back to the thrower. A dropped Present Bomb's blast radius pulses red on the ground until it goes off, and
a homing Robin rings the kart it is after. Group Hug, Ice Rink and Soot Cloud draw their reach on the ground; the
karts they catch carry a mark (pink, sooty grey; gold for the one on a Tow Hook). On a player's own phone, and in
their split-screen cell, soot darkens the picture, a hug glows pink with hearts and a hit flashes red.
- **The arena fights back.** Hot cocoa rises from the rim in stages and costs a balloon every few seconds to anyone
  left outside. Twice a match a **blizzard** (the Shake) whirls in from the hills: gravity and grip drop, everything
  is pulled toward the centre and the item boxes empty. The train and the swinging arms are solid: the locomotive's
  cowcatcher throws a kart aside and the arms shove karts away; Santa's sleigh drops presents that hold an item.
- **The winner** is the last kart with balloons, or the one with the most balloons when time runs out (3½ minutes by
  default; `popMinutes` in settings.json can make it 2 to 5). The winner then cruises a victory circle on the TV and on every phone.

| Items in play | Blizzard whirlwind |
|---|---|
| ![Early in a match: Switch is caught by a blast ring (DIRECT HIT), Pixel and Turbo drive past rows of textured gift boxes, and the ticker shows Cubix stealing balloons from Turbo and Wrench](docs/media/en/pop-items.jpg) | ![The BLIZZARD WHIRLWIND banner as the white-out sweeps over a boost strip and a kart beside a cracked ice patch with a natural, lobed edge](docs/media/en/pop-blizzard.jpg) |

### Kart pick and talents (Jingle Rally and Jingle Pop)

Before the practice of either kart game, every phone shows a **kart pick**: choose your car, its colour (every
player's colour is unique; colours others have taken are crossed out) and one of six talents, then tap Ready.

- **The car.** Six cars, shown as thumbnails in your paint: the all-round Dasher, the Gingersnap, the Snowplow, the
  Comet Sled, the Wind-Up and the Big Stocking. The chosen car's card shows its name, the car itself in real-time 3D
  (a rendered picture on a phone without WebGL), six bars (speed, acceleration, handling, weight, drift and
  off-road, with a tick at the Dasher's level), any special trait (better or worse grip on ice, higher jumps) and its
  pros and cons in words. Everything on the card comes from the numbers the physics uses, separately for Jingle Rally
  and Jingle Pop, and the pros and cons are its biggest gains and losses against the Dasher. Your car races in both
  kart games and stays yours for the rest of the session.
- **The TV** shows a card for every player with their real 3D car in the colour they chose, the car's name, their
  talent and whether they are ready; when there is room on the card it adds the car's top gain and loss
  ("+ Speed  - Ice"). A car that is changed hops on its card.

Practice starts when everyone is ready, after 40 seconds, or when the host starts it; anyone who does not choose
keeps the car, colour and talent they were given, and the picks carry over to the next round. Press the talent button
to use it; it then recharges for 40 seconds.

![The kart pick on the TV: a card per player with their avatar, their real 3D car in the colour they picked with its name (Comet Sled, Wind-Up, Snowplow, Gingersnap, Dasher, Big Stocking), their talent and a tick once they are ready; the talents with their 3D icons on the right, Ready 8 / 12 and Start now at the bottom](docs/media/en/tv-pick.jpg)

<p align="center">
  <img src="docs/media/en/phone-pick.jpg" width="260" alt="The kart pick on the phone: the six car thumbnails and the chosen car's card, the Snowplow in live 3D with its six stat bars (weight and off-road at 5) and its pros (heavy, shoves rivals; barely slows on snow) and cons (low top speed, slow off the line), then the colour grid and the Ready button">
</p>

| Talent | In Jingle Pop | In Jingle Rally | Recharge |
|---|---|---|---|
| Sugar Rush | A 1.6 s turbo with the ram flag: ram a rival to steal a balloon | A 1.6 s turbo that shoves aside any kart you hit | 40 s |
| Group Hug | Rivals within 14 m steer into each other for 2 s (never into you); a rival on its own wobbles | The same: nearby rivals swerve off their line into each other for 2 s (the pull lets go near the road's edge) | 40 s |
| Ice Rink | A patch of ice at your kart (6 s); only you keep your grip | An ice patch behind you (8 s); only you keep your grip | 40 s |
| Tow Hook | Reels the rival you aim at toward you for about 1 s; when you meet, you steal a balloon | Hooks the kart ahead (up to 60 m): it is held to three-quarter speed for 1.2 s while you are pulled along, then you slingshot past | 40 s |
| Soot Cloud | Rivals within 12 m are covered in soot for 3 s (their phone view goes dark) | The same | 40 s |
| Switcheroo | Swap places with the rival you aim at | Swap places with the kart directly ahead, if it is within 30 m | 40 s |

A Tow Hook or Switcheroo with nobody to reach is not used up.

**Jingle Rally items** (from the rows of gift boxes; see "Items" under Jingle Rally). Items go into the two item slots;
the talent keeps its own button beside them:

| Item | What it does | Who tends to get it |
|---|---|---|
| Snowball | thrown straight ahead, curving a little toward a kart; spins out the kart it hits | mostly the front |
| Curling Stone | slides ahead and bounces off the road edges for five seconds | everyone |
| Snowball Trio | three snowballs orbit the kart and block a hit; throw them one by one | middle |
| Homing Robin | always launches: homes in on the kart one place ahead when it is within reach, otherwise flies along the road and homes in on the first rival it sees; spins it out | not the leader |
| Snow Owl | flies down the track, knocking aside anyone in its path, and dives on the leader | rare, 5th place and back only |
| Candy Cane Boomerang | flies out, hits up to three karts and comes back to you | everyone |
| Cocoa Turbo | one strong boost | everyone |
| Triple Cocoa | three boosts | middle and back |
| Eggnog Slick | a puddle dropped behind you; spins out up to three karts | mostly the front |
| Prank Present | a fake item box dropped behind; it bursts and bounces the kart up | mostly the front |
| Jack-in-the-Box | a spring trap dropped behind; it throws the kart high | mostly the front |
| Pudding Splat | splats the screens of everyone ahead for four seconds | middle and back |
| Blizzard | everyone else is frosted: slower and a little dizzy for about two seconds | back half only |
| Shooting Star | five seconds of autopilot at speed, invincible, shoving karts aside | back half only, mostly last |
| Golden Bell | six seconds of invincibility with a boost, knocking karts aside | back half only |
| Gift Swap | swaps places with a kart one to three places ahead | rare, back half only |
| Mistletoe Magnet | tows you toward the kart one place ahead, then slingshots you past | not the leader |
| Bauble Shield | blocks one hit for twelve seconds | mostly the front |

## Live broadcast

In the kart games the TV is a live sports broadcast rather than a fixed camera.

![A replay on the TV: the REPLAY stamp with the move (a lead change) and the driver, Tin Can fighting for the lead side by side in a pack of karts past loose presents, the LEAD CHANGE lower third, and the live race in the corner inset](docs/media/en/tv-replay.jpg)

- **The director** picks the shots by itself: the start-grid sweep, the leader, the closest battle, a helicopter view,
  trackside and long-lens cameras for big air, a crash camera, the finish line and the winner. In Jingle Pop it goes to
  duels, hunted karts with one balloon left, item hits, pops, gremlin attacks, knock-outs, the closing cocoa and the
  winner.
- **Highlights and replays.** Overtakes, lead changes, big hits, jumps, falls, pops and steals become highlight
  shots. The best moments are replayed from another angle, between a snowflake-and-ribbon wipe, while the race goes
  on in a **picture-in-picture inset** marked LIVE; the game never waits for a replay. Replays run at normal speed;
  only close calls (a pass or lead change fought wheel to wheel, a photo finish) slow down around the peak.
- **Callouts.** A REPLAY stamp with the move, the driver and the speed, an event bug in the corner, lower thirds for
  lead changes, a last-lap lead change and the finish, a ticker of race events, the standings tower and the minimap,
  where every driver is their own tagged badge (the replay inset sits under it). In Jingle Pop the balloon list on the
  left is the ranking, and the arena radar on the right is a snow globe rendered in Blender (a snowy floor under glass,
  a brass rim with a star, a turned walnut base with a brass plaque, holly sprigs): the centre tree, the gingerbread
  house, the train tunnels, the cannons and the workshop as small icons, the train's track, the gift boxes, the rising
  cocoa, and every driver as their badge with their initials (a gremlin's dimmed, a knocked-out kart gone). The
  minigame badges, talents, items and ticker events of both kart games use 3D icons rendered from the same models.
- **The subject stays in view.** Karts are never faded or hidden. When another kart or the scenery would block the
  kart a shot is about, the camera swings round to a clear angle (or stands back with a longer lens) instead, and no
  lens ever goes under the road or into a hill.
- **Wide by default.** Most shots show a kart with the road, the karts round it and the scenery, about an eighth of
  the picture high. Hits, pops, steals, landings and the finish line get a medium framing; only a crash, a fall, the
  eliminating pop, a photo finish and the winner get a brief close-up. No camera looks down on a kart from more than
  40 degrees, comes nearer than 5 m, or crops the kart.
- **Jumps.** The cameras don't ride up with a flying kart: they hold near take-off height, so the kart visibly rises
  and drops through the frame, with a small dip as it lands.
- **The reel.** Before the results the three best moments of the race play once more.
- **Calm cuts.** A shot holds for a few seconds unless something urgent happens, and props, hills and tunnel portals
  between the camera and its kart turn see-through instead of forcing a cut. In Jingle Pop the whole picture cuts at
  most once a second, a camera rises over an obstacle rather than cutting away, and a kart that is carried back is
  followed with one clean cut instead of a slide across the arena. The big Christmas tree in the middle is kept out of
  the way: the cameras film from the side of the tree where the karts can be seen, step round the kart (or duck under
  the branches) when the tree comes between them, move on to other action when there is no way round, and wherever
  the tree still stands between the camera and the karts it turns semi-transparent in a soft circle around them.

With one to four human players and split screen on, there are no highlights, replays or inset: the players need their
own views.

## White elephant gift exchange

After the podium (if it is on in the settings), every human player who brought a gift takes part. Bots never do.
There is one gift per participant, and the exchange needs at least two human players.

**Rules**
- **Turn order: worst-ranked first.** On your turn, **unwrap** a new gift or **steal** one that has already been
  unwrapped.
- **Unwrapping**: any phone photographs the gift; the photo makes you its owner and appears on the TV and every
  phone. A local AI model crops the photo to the gift; the original is always kept.
- **Stealing**: the player you robbed takes the next turn, and cannot steal back the gift just taken from them.
  The **steal limit** (default 2) locks a gift once its holder has been robbed that many times (per player), or
  once the gift itself has been stolen that many times (per gift).
- **Jump-in countdown** (default 5 s, 0 = off): before each fresh turn, any player who ranks **higher** than the next
  player and is still waiting can tap **"I'll go next!"** to take this turn instead. The first tap wins. The jumper's
  own later turn is used up, and the skipped player stays next in line. There is no countdown when a robbed player
  must go next.
- **Host tools**: skip the countdown, skip a turn, ask for a new photo of any gift (**Retake**), and switch each
  photo between the auto-crop and the original.

**The jump-in countdown and an unwrap.** A gift photo has just arrived and been auto-cropped (the crop badge is in
the corner of the frame). The next player is waiting while higher-ranked players can still jump in.

![Unwrap reveal with the jump-in countdown](docs/media/en/we-jumpin.jpg)

**A steal.** The gift flies from the victim to the thief, the thief looks sneaky and the victim pouts. The dots
under a photo count its steals, and a padlock means the gift is safe.

![A steal](docs/media/en/we-steal.jpg)

**The gallery with hover preview.** The host points at any photo to see it large. The preview opens on whichever side
keeps the thumbnail visible, with **Retake** and **Show original / Use auto-crop** buttons for the host. Below, the
preview on the right is marked "auto-cropped". In the middle is the reveal card of a bonsai that was just unwrapped,
its photo already cropped to the plant.

![Gallery with hover preview](docs/media/en/we-gallery.jpg)

**Who got what.** The final screen shows the ranking and each player's gift; it is saved to the history.

![Final screen with ranking and gifts](docs/media/en/we-finished.jpg)

*The gift photos in these screenshots are public-domain / CC0 stock photos sent through the scripted test phones
(sources in [docs/media/CREDITS.md](docs/media/CREDITS.md)).*

## Scoring and ranking

- **Points for a round = the number of players you beat** in that minigame. Tied players share a place and score
  the same. Players who joined late earn nothing for rounds they missed.
- **Ranking**: total points, then the sum of the squared round points (one great round beats several average
  ones), then the earlier join.
- **Minigame order** is shuffled at the start. With more rounds than minigames, each pass is reshuffled, and the
  same minigame never comes twice in a row.
- **Time limit** (optional): when it runs out, either the current minigame is aborted (and not scored) or it is
  played to the end, depending on the setting; then the podium follows. Paused time does not count.
- **Quitting** counts as being eliminated at that moment. The player keeps their points and stays in the ranking,
  marked as left, and can come back on the same phone before the game ends.

## Bots and demo mode

- **Total players** (off by default, up to 36): bots fill the places that humans don't take. In the lobby a joining
  human replaces a bot, and a leaving human brings one back. Once the game has started, bots stay until the end, and
  their points count.
- **Skill**: Easy, Normal, Hard or Expert, for all bots or per bot (click a bot card in the lobby). Bots have
  original names and a robot badge. A human can take a bot's character or name, and the bot picks another.
- **Personalities** in the kart games, fixed for a race and different for each bot. In Jingle Rally the bots spread
  across the road on lanes of their own instead of driving nose to tail, take different shortcuts by their appetite
  for risk, and pass, cover and make small mistakes each in their own way. In Jingle Pop each bot is a hunter, an
  evader, a collector, an opportunist or a defender with its own home ground in the arena, and the bots share out the
  prey and the item boxes instead of all chasing the same one.
- **Demo mode**: with no phones joined, Start becomes **Start demo**. The game then plays itself: practice is
  skipped, every screen advances on its own, and it loops into a new game. Between minigames a DEMO ribbon and a
  "Join now!" card with the Wi-Fi details show; both hide while a minigame is on screen. When a phone joins, the game returns to the lobby at the next round break. Demo games are not saved to
  history.

![Demo mode](docs/media/en/tv-demo.jpg)

## Saving, history and settings

- **Autosave** on every change: if the laptop or the game stops, the game continues where it was. A minigame that
  was interrupted restarts from its practice. The host can also **save and load by name** at any time.
- **History** keeps every finished game: final ranking, points per round, settings changes and the gifts with their
  photos and owners. The host can also switch a gift between the auto-crop and the original there.
- **Settings persist**: every host setting (game, audio, language, hotspot, internet source, fullscreen) is saved
  as soon as it changes. Phones remember their own settings.
- Everything stays **on the laptop** in `%LOCALAPPDATA%\PartyElephant` (settings, saves, history, photos, logs).
  The Azure app stores nothing. Only with TMC sign-in on do the round results of signed-in players also go to Party
  Elephant Online (queued on disk until the service takes them).

![History](docs/media/en/tv-history.jpg)

## Install, repair, uninstall

Download `PartyElephant-<version>-Setup.exe` and run it (one UAC prompt; the installer is not code-signed yet, so
SmartScreen may ask you to confirm). It installs:

- the game and its server (self-contained, no .NET or Godot needed) to `C:\Program Files\PartyElephant`, with a
  Start-menu shortcut and an optional desktop shortcut. To install somewhere else, choose another folder on the
  wizard's **Select Destination Location** page (first install only; repair and update keep the folder), or pass
  `/DIR`;
- a **one-time network setup**, so the game never needs administrator rights later:
  - captive-portal entries in `hosts.ics` for phones;
  - two firewall rules for the game's server only: the captive portal from the hotspot network, and WebRTC from the
    laptop's local networks so that an internet-provider phone can connect directly;
  - a hotspot client limit of 36.

**Repair**: run the setup again, or use **Modify** in *Settings › Apps › Installed apps*. It restores every file,
re-applies the network setup, and keeps settings, saves, history and photos. Repair also upgrades an older network
setup, which the game's network menu reports as "from an older version".
**Uninstall** removes the program and exactly the network changes it made, restores your own hotspot settings,
and asks whether to keep or delete your settings, saves, history and gift photos (default: keep).

**Unattended / command-line install.** The setup and the uninstaller accept the standard Inno Setup switches plus
a few of our own:

| Switch | Meaning |
|---|---|
| `/DIR="folder"` | install folder (first install only) |
| `/SILENT` / `/VERYSILENT` | progress window only / no windows at all (on an installed copy: repair or update) |
| `/SUPPRESSMSGBOXES` | answer message boxes with their default |
| `/MERGETASKS="desktopicon"` | also create the desktop shortcut |
| `/LANG=en` / `/LANG=zhtw` | wizard language |
| `/LOG="file"` | write a setup log there |
| `/FORCECLOSEAPPLICATIONS` | force-close the game if it does not close by itself |
| `/KEEPUSERDATA` / `/DELETEUSERDATA` | uninstaller: keep / delete settings, saves, history and photos without asking |

```bat
:: unattended install to another folder, with a desktop shortcut and a log
PartyElephant-0.1.0-Setup.exe /VERYSILENT /SUPPRESSMSGBOXES /DIR="D:\Games\PartyElephant" /MERGETASKS="desktopicon" /LOG="%TEMP%\pe_setup.log"
:: silent repair (the same setup on an installed copy)
PartyElephant-0.1.0-Setup.exe /VERYSILENT /SUPPRESSMSGBOXES
:: silent uninstall, keeping settings, saves, history and photos
"%ProgramFiles%\PartyElephant\unins000.exe" /VERYSILENT /SUPPRESSMSGBOXES /KEEPUSERDATA
```

The full switch list, the exit codes (for example 21 = installed but the network setup failed, 7 = the game was
still running) and the manual test checklist are in [docs/INSTALL.md](docs/INSTALL.md) §4–§5 and §9.

## System requirements and status

**Host laptop**
- Windows 11 (developed on Windows 11 Pro), 64-bit.
- A Wi-Fi adapter that can run the Windows **Mobile Hotspot** while connected to Wi-Fi. Windows allows 8 hotspot
  clients by default; the installer raises the limit to 36, but whether a given driver honours that is untested.
- A GPU for Godot's Forward+ renderer (Vulkan or Direct3D 12). DirectML speeds up the photo crop; it also runs on
  the CPU.
- An internet connection during play (laptop Wi-Fi/Ethernet, or a player's phone).
- A TV or projector over HDMI. The game renders at any resolution (designed for 1920×1080, vector UI for 4K).

**Phones**: a current browser (Chrome, Safari, Edge, Samsung Internet, Firefox). Motion games need motion sensors
(iPhone asks for permission once per page). The camera is used only to photograph gifts.

**What has been verified** (on the development laptop: Ryzen AI Max+ 395, Radeon 8060S, MediaTek MT7925 Wi-Fi,
Windows 11 Pro):
- Whole games with bots and scripted test phones at 4, 12 and 36 players, including pause/kick/resume, saving,
  podium, demo mode and a white elephant with real photo uploads, jump-ins and steals. All four minigames run at
  60 fps with 36 players.
- The phone page against the real server in a headless browser at phone sizes (join, all four controllers with
  touch fallbacks, white elephant, camera with a fake video device).
- The kart games with 12 and 36 bots: the TV holds 60 fps with 36 karts, replays included. The phone's own kart
  physics matches the laptop's to about 0.1 m on average in scripted drives, and with simulated latency the kart on
  the phone stays on average about 0.2 m (direct) to 0.4 m (relay) from where the laptop has it. Phone rendering was measured in
  headless Edge on the laptop only.
- The Azure relay and direct WebRTC from a real Chromium browser (on the same machine): direct about 15 ms and relay
  about 150 ms round trip, with switching both ways.
- Starting, restarting and stopping the hotspot, and restoring the user's own hotspot settings, also after a
  simulated crash. Captive portal answers (over loopback), a Wi-Fi scan, and dry runs of joining networks.
- Auto-crop with the real model: about 0.2 s per photo on the GPU and 0.4 s on the CPU.
- The installer builds. It has not been run.
- Party Elephant Online: the rotation in unit tests and a multi-hour soak with players joining and leaving; the service
  (sign-in, store, WebSocket play, TV feed, admin API) in its tests; the phone's online mode, the TV view and the admin
  console in headless browsers against stubs; the own-kart, glider, runner and ball prediction behind a simulated
  round trip; Sizzle Cube's own-pan prediction for parity with the server's physics and, with the split-screen watch
  view, in a headless browser.

**Not tested yet** (needs real hardware and a person):
- **Real phones**: motion sensors and calibration, flick thresholds, vibration, the iPhone switch tick, audio,
  the camera, the sign-in popup on iPhone and Android, and the popup → browser hand-off.
- More than 8 phones on the hotspot, 36 real phones at once, and phones on other networks (no TURN server: such
  phones stay on the relay).
- Internet source B (a phone's hotspot, USB or Bluetooth tethering), switching Wi-Fi networks for real, and DFS
  channels. In particular, the provider phone's direct link to the laptop over its own hotspot. The biggest open
  question is whether phone browsers offer a connection on their hotspot interface while on mobile data; if not,
  that phone plays over the relay. (The candidate policy and simulated provider-phone setups were tested on the
  development laptop.)
- How Sizzle Cube's new pan-toss physics feels on real phones (flick strength, tilt direction; tuned with bots and
  simulation only).
- Sizzle Cube's live 3D phone view on real phones: smoothness, battery and heat (tested only in headless Edge on a
  laptop so far), and the lag over the Azure relay.
- The phone's sizzle sound on iPhone, and how the new Bumper pop-ups, charge-up dash and Trapdoor shove feel with
  real players (tuned with bots).
- The kart games on real phones: tilt steering and its axis signs on iOS and Android, how driving feels, frame rate,
  battery and heat with 36 karts, haptics, and whether the graphics benchmark picks a sensible level.
- Running the installer: UAC, the network setup, repair, uninstall and Modify.
- Fullscreen on a 4K TV, and the game's sound and music, which no one has listened to yet.
- Party Elephant Online with many real players at once, especially over the internet route, and TMC sign-in at a
  party with real phones.

## Build from source

Prerequisites: [.NET 10 SDK](https://dotnet.microsoft.com/), Godot **4.7.2 .NET** (mono build, with export
templates for a release build), Windows PowerShell; for the installer also Inno Setup 6.7+ (rcedit optional).

```powershell
git clone https://github.com/blhsing/PartyElephant.git
cd PartyElephant
powershell -ExecutionPolicy Bypass -File tools\fetch-models.ps1     # auto-crop model (179 MB, SHA-256 checked)
dotnet test tests\PartyElephant.Tests                                # rules, simulations, server

# The server alone with 12 bots, and the phone page at http://localhost:47801/?room=DEV
$env:Transport__EnableCloud = "false"
dotnet run --project src\PartyElephant.Server -- --dev --bots 12 --no-network

# The TV game in a window with bots playing a whole game by themselves (builds the server privately)
powershell -ExecutionPolicy Bypass -File tools\godot\run.ps1 -GameArgs "--win --dev --bots 8 --autoplay" -Timeout 900

# Release: server publish + Godot export + installer -> dist\PartyElephant-<version>-Setup.exe
powershell -ExecutionPolicy Bypass -File tools\build.ps1
```

You can also open `game/` in the Godot editor. The game starts the server from the source tree (`dotnet run`) when
there is no installed copy. Useful game switches: `--win` (window instead of fullscreen), `--mute`, `--dev`,
`--bots N`, `--lang=en|zh-TW`, `--autoplay`, `--warmup` (warm up the graphics for every minigame without starting the
server, then quit). The release export runs Godot's shader baker (on in the export preset), which needs the GPU, so
`tools\build.ps1` exports with the Vulkan driver instead of `--headless` and an editor window shows briefly. The full list is in the
[engineering contract](docs/ARCHITECTURE.md) §5.1. The Azure app (`src/PartyElephant.Cloud`) is deployed with
`deploy\deploy-azure.ps1`, which needs access to the Azure App Service.

## Project layout

| Folder | What |
|---|---|
| `src/PartyElephant.Core` | rules: session, scoring, settings, white elephant, bots, the six minigame simulations (no engine dependency) |
| `src/PartyElephant.Server` | the laptop server: game loop, phone and TV protocols, WebRTC + Azure relay, captive portal, photos and auto-crop, saves |
| `src/PartyElephant.Net` | Windows hotspot, internet source switching, the one-time elevated network setup |
| `src/PartyElephant.Cloud` | the Azure app: phone page, WebRTC signaling, relay (stateless), and the internet front of Party Elephant Online |
| `src/PartyElephant.Online` | Party Elephant Online: the always-on game service (rotation, phone WebSocket and TV feed, TMC sign-in, player store, the hosts' speech, admin API and console) |
| `game/` | the Godot 4 .NET game: TV screens, minigame scenes, characters, audio, host input |
| `web/play` | the phone controller page (vanilla JavaScript, no build step), with the online mode (`js/online/`) and the browser TV view (`js/tv/`) |
| `tests/PartyElephant.Tests` | xUnit tests |
| `installer/`, `tools/` | Inno Setup script; build, model download, Godot and audio tools |
| `assets-src/`, `data/` | generators for characters, UI props and the logo; the avatar catalogue |
| `deploy/` | Azure deployment, the online service's installers (`deploy/online/`) and the transport test harness |
| `docs/` | design ([PLAN](docs/PLAN.md)), [engineering contract](docs/ARCHITECTURE.md), [protocol](docs/PROTOCOL.md), [network](docs/NETWORK.md), [install](docs/INSTALL.md), [audio](docs/AUDIO.md), [models](docs/MODELS.md), [visual design](docs/DESIGN.md), [online service](docs/ONLINE_SERVICE_PLAN.md), [TMC sign-in on the laptop](docs/TMC_LAPTOP_MODE.md), progress notes |

## Credits and licenses

Party Elephant is by Ben Hsing. The code, characters, UI, logo and minigames are original to this project.
Characters, props and the logo were generated with Blender and Pillow scripts (`assets-src/`), without AI image
generation. The minigames borrow familiar party-game *mechanics* only; their names, characters, art and music are
our own.

**License.** The source code is released under the **[MIT License](LICENSE)** (Copyright (c) 2026 Ben Hsing).
Bundled third-party assets and models keep their own licenses: see [NOTICE.md](NOTICE.md) and the files it links.
The game's music was generated with YuE2, whose weights are licensed CC BY-NC 4.0. So the music, and any released
build that ships it, is for **non-commercial use only**.

Third-party material:

| What | Source | License |
|---|---|---|
| Music (most tracks) | generated with **YuE2** (m-a-p/YuE2-3B), instrumental takes; details in [docs/AUDIO.md](docs/AUDIO.md) | **CC BY-NC 4.0 → released builds are for non-commercial use** while these tracks are included |
| Sound effects | synthesized for this project, partly layered with **Kenney** sample packs | Kenney: CC0 1.0 |
| Fonts | **jf open 粉圓 (Huninn) 2.1** by justfont; **Fredoka** | SIL Open Font License 1.1 |
| Gift photo auto-crop model | **IS-Net** general-use (DIS, xuebinqin/DIS), ONNX export via the rembg model mirror | Apache License 2.0 (rembg: MIT) |
| ONNX Runtime + DirectML | Microsoft | MIT (DirectML.dll: Microsoft DirectML redistributable license) |
| WebRTC for .NET | **SIPSorcery** 10.0.17 | BSD 3-Clause with an additional use restriction (see the package's LICENSE.md) |
| Image processing | **SkiaSharp** | MIT |
| Game engine | **Godot Engine** 4.7.2 | MIT |
| Installer | **Inno Setup**; Traditional Chinese translation by GoneTone, Anbang LI, Enfong Tsao, Samuel Lee | Inno Setup license |
| Gift photos in the screenshots | Openverse / Wikimedia Commons / Flickr | CC0 / public domain, see [docs/media/CREDITS.md](docs/media/CREDITS.md) |

Per-module details: [assets-src/LICENSES.md](assets-src/LICENSES.md), [web/play/LICENSES.md](web/play/LICENSES.md),
[docs/AUDIO.md](docs/AUDIO.md), [docs/MODELS.md](docs/MODELS.md), [docs/INSTALL.md](docs/INSTALL.md).

## Architecture

How the TV game, the laptop server, the Azure app and the phones fit together, with diagrams of joining, the game
flow, the minigame pipeline, the white elephant, the photo pipeline, persistence and the network module:
**[ARCHITECTURE.en.md](ARCHITECTURE.en.md)**. The module-by-module interface contract is in
[docs/ARCHITECTURE.md](docs/ARCHITECTURE.md).
