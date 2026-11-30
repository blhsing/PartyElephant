# Party Elephant — installer, repair and uninstall

Owner: installer module (`installer/**`, `tools/build.ps1`, `tools/version.txt`, this file,
`docs/progress/installer.md`). Requirements: `docs/PLAN.md` §7a.

## 1. Build

```
powershell -NoProfile -ExecutionPolicy Bypass -File tools\build.ps1 [-ServerOnly] [-AllowMissingIcon]
    [-SkipServer] [-SkipGame] [-NoInstaller] [-GodotTimeoutMinutes 30]
```

| Step | What happens | Output |
|---|---|---|
| icon | `game\assets\branding\app.ico` (art director). Missing → the build stops, unless `-AllowMissingIcon`, which uses `installer\placeholder.ico` and prints a warning | — |
| snapshot | copies `src\PartyElephant.{Core,Net,Server}` and `game\` (without `bin`, `obj`, `.godot`) to `build\snap\` with the same relative layout. Server publish and Godot export run there, so the build never writes into the `bin\`/`obj\`/`.godot\` folders other engineers are building into, and it builds one consistent moment of the sources. The snapshot's own `.godot` import cache and `obj\` folders persist between builds | `build\snap\` |
| server | `dotnet publish -c Release -r win-x64 --self-contained` with the icon, version, company and product stamped. Then checks that `PartyElephant.Server.exe --pe-net-setup` answers with its usage text (exit 2) **without** starting the server: the installer runs that switch elevated, and a server that started instead would bring up the hotspot and leave the installer waiting forever | `build\server\` |
| game | Godot console exe `--headless --import`, then `--export-release "Windows Desktop" build\game\PartyElephant.exe` (preset from `game\export_presets.cfg`). If `game\` has no `.sln` (Godot needs one to export C#), one is generated **in the snapshot only**, with a warning. Godot exits 0 even when the C# part fails, so the build fails unless `build\game\data_*\` (the .NET assemblies, `data_PartyElephant.Game_windows_x86_64`) exists and the log has no .NET export errors. Then rcedit stamps the file/product version from `tools\version.txt` and the company name (and the icon only if the preset sets none; nothing when `embed_pck=true`). `-ServerOnly`: no Godot; a small placeholder `PartyElephant.exe` is compiled from `installer\stub\StubGame.cs` with the .NET Framework `csc.exe` that ships with Windows | `build\game\` |
| app | install layout: game export + `server\` + `PartyElephant.ico` | `build\app\` |
| installer | `ISCC installer\PartyElephant.iss` | `dist\PartyElephant-<version>-Setup.exe` (`-ServerOnly`: `dist\PartyElephant-<version>-ServerOnly-Setup.exe`, so a test build is never mistaken for a release) |

- Version: `tools\version.txt` (`major.minor.patch`). It goes into the setup, "Installed apps", the server exe and
  the game exe.
- Tools: Inno Setup 6.7+ (`%LOCALAPPDATA%\Programs\Inno Setup 6\ISCC.exe`), Godot 4.7.2 .NET console exe with export
  templates, .NET 10 SDK, rcedit (optional). Overrides: `$env:PE_ISCC`, `$env:PE_GODOT`, `$env:PE_RCEDIT`.
- `-SkipServer` / `-SkipGame` reuse `build\server` / `build\game`; `-NoInstaller` stops after `build\app`.
- Logs of every tool run: `build\logs\*.log`. Tools that hang are killed after a timeout (only the process the
  script started, by PID).
- `build\` and `dist\` are git-ignored.

### Quick update of an installed game (everyday changes)

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools\quick-update.ps1 [-SkipServer] [-Wait] [-InstallDir <dir>]
```

Builds `build\app` without the installer (`build.ps1 -NoInstaller`; the server is rebuilt only when `src\` changed)
and copies the changed files into the installation with one elevated `robocopy` (about 20 s instead of a ~3-minute
installer build + install). It never runs the network setup and never touches the uninstaller or `setup\`, so use the
full installer for releases, first installs and any change to the network setup (`src\PartyElephant.Net`,
`installer\`). The installed game must be closed (`-Wait` waits for it). The install folder comes from the
uninstall registry key (fixed AppId), else `%ProgramFiles%\PartyElephant`.

## 2. What gets installed

| Item | Where |
|---|---|
| Game (Godot export: `PartyElephant.exe`, `PartyElephant.pck`, `data_PartyElephant.Game_windows_x86_64\`) | `%ProgramFiles%\PartyElephant\` |
| Server (self-contained) | `%ProgramFiles%\PartyElephant\server\PartyElephant.Server.exe` |
| App icon (shortcuts, Installed apps) | `%ProgramFiles%\PartyElephant\PartyElephant.ico` |
| Copy of the setup (for "Modify" in Installed apps) | `%ProgramFiles%\PartyElephant\setup\PartyElephant-Setup.exe` |
| Uninstaller | `%ProgramFiles%\PartyElephant\unins000.exe` (+ `.dat`) |
| Start-menu shortcut (all users) | `派對大象` (Chinese setup) or `Party Elephant` (English setup) |
| Desktop shortcut (all users, optional, unchecked by default) | same name as the Start-menu shortcut |
| Installed apps entry | same name as the shortcuts, publisher Ben Hsing, link https://github.com/blhsing/PartyElephant, Modify + Uninstall |
| Network setup record (written by the server's setup) | `%ProgramData%\PartyElephant\network-setup.json` |
| User data (never written by the installer) | `%LOCALAPPDATA%\PartyElephant\` |

- **Shortcut name**: one language only (never both): the setup language of the first install (custom message
  `AppTitle`: zh-TW `派對大象`, en `Party Elephant`). It is recorded in `HKLM\Software\PartyElephant\Setup`
  (`ShortcutName`, removed on uninstall), so a repair or update run in the other language keeps the same shortcut and
  Installed-apps name, and the uninstaller removes exactly that shortcut. Updating from a build that used the old
  two-language name `派對大象 Party Elephant` deletes those shortcuts first.
- Per-machine install, administrator rights required (one UAC prompt when setup starts). App id
  `{CB83B92F-AC00-4F82-AF93-DA79CD2A5041}` — never change it; it is how Windows and setup find the installation.
- The install folder can be changed on the first install only; repair and update keep it.
- The setup icon, uninstaller icon, shortcut icons, Installed-apps icon and server exe icon are all
  `game\assets\branding\app.ico`; the game exe gets it from the export preset (`application/icon`).

## 3. Behaviour

### Install
1. Checks that the game is not running (see *Running game* below).
2. Copies every file (`ignoreversion`; earlier program items are deleted first so the copy is exact).
3. Runs the one-time elevated network setup (setup is already elevated, so there is no second prompt):
   `server\PartyElephant.Server.exe --pe-net-setup install --max-clients 36` — `hosts.ics` captive-probe block,
   firewall rules `PartyElephant - captive portal (TCP 80)` and `PartyElephant - WebRTC (UDP 47810-47909)` scoped to
   the installed server exe and the hotspot subnet, and `WifiMaxPeers = 36` (previous value recorded). Details:
   `docs/NETWORK.md` §5.
4. If that fails, a page **"Network setup did not complete"** shows the exit code, the setup's output and the log
   path; the install still completes and the game shows the problem in its network menu (`SetupDone` false).
   Silent installs return exit code **21** in that case.
5. Finished page with "Launch" (runs the game as the original, non-elevated user).

### Repair / update (maintenance page)
Running any Party Elephant setup on a machine that has it installed — or **Modify** in *Settings › Apps ›
Installed apps* (which runs the cached copy with `/MAINTENANCE`) — first shows **"Party Elephant is already
installed"**:
- **Repair** (same version) / **Update to version X** (different version): closes the game if needed, reinstalls
  every program file, keeps the install folder and the desktop-shortcut choice, and runs the network setup again
  (idempotent: it replaces its own block and rules and keeps the originally recorded `WifiMaxPeers` value). Settings,
  saves, history and gift photos in `%LOCALAPPDATA%\PartyElephant` are not touched.
- **Remove**: starts the uninstaller and closes setup.
- Silent runs (`/SILENT`, `/VERYSILENT`) on an installed copy always repair/update.

### Uninstall
1. **Running game**: if our game or server is running, asks *"Party Elephant is running. Close it now?"* (see below).
   If it stays running, the uninstall is refused (nothing is changed).
2. **Hotspot**: `PartyElephant.Server.exe --pe-net-setup restore-hotspot` puts the user's own Mobile Hotspot
   name/password/band/on-off and idle-timeout setting back if a killed game run left its backup
   (`%LOCALAPPDATA%\PartyElephant\hotspot-restore.json`); otherwise it does nothing.
3. **Network**: `PartyElephant.Server.exe --pe-net-setup uninstall` removes exactly what setup added: our block in
   `hosts.ics` (other lines kept; the file deleted only if setup created it and nothing else is left), the backup,
   the two firewall rules by name, `WifiMaxPeers` back to its old value (or deleted), the state record. A failure is
   reported in a message box with the log path; the program is removed anyway.
4. Program files, shortcuts, the cached setup and the Installed-apps entry are removed.
5. **User data**: *"Also DELETE your settings, saves, game history and gift photos?"* with the folder path —
   default **No** (keep). Only `%LOCALAPPDATA%\PartyElephant` **of the Windows account running the uninstall** is
   covered; other accounts' folders stay.

### Running game (install, repair, uninstall)
Only processes whose full path is this installation's `PartyElephant.exe`, `PartyElephant.console.exe` or
`server\PartyElephant.Server.exe` are considered (WMI query by path); nothing else is ever closed.
1. Ask the user (silent: yes). 2. Send `WM_CLOSE` to the game's visible windows and wait up to 20 s (the game
stops its server, which restores the hotspot settings). 3. A server still running without the game gets Ctrl+C on
its console (ASP.NET Core shuts down cleanly) — only if every process on that console is ours — and up to 15 s.
4. Still running: *"Force it to close?"* (default No; silent: No unless `/FORCECLOSEAPPLICATIONS`) → `taskkill /F
/PID` on those exact PIDs. 5. Still running → setup stops on the "Preparing to install" page (exit 7) / the
uninstaller refuses.

### Language
zh-TW on any Chinese Windows display language (zh-TW, zh-HK, zh-MO directly; zh-CN, zh-SG through the `zhtwhans`
entry, which is the same zh-TW text registered as LanguageID `$0804`, because Inno Setup never picks a Traditional
language for a Simplified UI); English otherwise. Force with `/LANG=en` or `/LANG=zhtw`. Repair keeps the language
of the first install; the uninstaller uses the install language.

## 4. Command line

All standard Inno Setup switches work. The useful ones:

| Setup switch | Meaning |
|---|---|
| `/SILENT` | progress window only, no questions (on an installed copy: repair/update) |
| `/VERYSILENT` | no windows at all |
| `/SUPPRESSMSGBOXES` | answer message boxes with their default (close the running game: yes; force close: no) |
| `/LOG="file"` | log file (a log is always written to `%TEMP%\Setup Log <date> #nnn.txt` anyway) |
| `/DIR="folder"` | install folder (first install only) |
| `/TASKS="desktopicon"` / `/MERGETASKS="desktopicon"` | create the desktop shortcut |
| `/LANG=en` / `/LANG=zhtw` | wizard language |
| `/NORESTART`, `/NOCANCEL`, `/HELP` or `/?` | see Inno Setup help |
| `/MAINTENANCE` | (custom) on an installed copy, open straight on the maintenance page (used by Modify) |
| `/FORCECLOSEAPPLICATIONS` | (custom) when the game does not close gracefully, force-close it without asking |
| `/NONETSETUP` | (custom, testing) skip the network setup step |

| Uninstaller switch (`"%ProgramFiles%\PartyElephant\unins000.exe" …`) | Meaning |
|---|---|
| `/SILENT`, `/VERYSILENT`, `/SUPPRESSMSGBOXES`, `/LOG="file"`, `/NORESTART` | as above (a log is always written to `%TEMP%\Uninstall Log …` anyway) |
| `/DELETEUSERDATA` | (custom) make "delete user data" the default answer (silent: deletes it) |
| `/KEEPUSERDATA` | (custom) keep user data without asking |
| `/FORCECLOSEAPPLICATIONS` | (custom) as above |

Examples:
```bat
:: unattended install with a desktop shortcut and a log
PartyElephant-0.1.0-Setup.exe /VERYSILENT /SUPPRESSMSGBOXES /MERGETASKS="desktopicon" /LOG="%TEMP%\pe_setup.log"
:: unattended repair (same command on an installed copy)
PartyElephant-0.1.0-Setup.exe /VERYSILENT /SUPPRESSMSGBOXES
:: unattended uninstall, keep user data (default)
"%ProgramFiles%\PartyElephant\unins000.exe" /VERYSILENT /SUPPRESSMSGBOXES
:: unattended uninstall, delete user data too
"%ProgramFiles%\PartyElephant\unins000.exe" /VERYSILENT /SUPPRESSMSGBOXES /DELETEUSERDATA
```

## 5. Exit codes

| Setup | Meaning |
|---|---|
| 0 | installed / repaired / updated, network setup OK (also `/?`) |
| 1 | setup failed to initialize |
| 2 | cancelled before installing (also: the maintenance page's *Remove* was chosen — the uninstaller then runs on its own) |
| 3, 4 | fatal error before / during installation (Inno Setup) |
| 5 | cancelled during installation |
| 7 | "Preparing to install" stopped: the game is still running |
| 8 | preparing needs a restart (Inno Setup; not expected) |
| **21** | installed, but the **network setup failed** (see the log and `%LOCALAPPDATA%\PartyElephant\logs\network-setup.log`) |

The network setup itself (`PartyElephant.Server.exe --pe-net-setup …`): 0 ok, 1 failed, 2 usage, 3 not elevated.

Uninstaller: 0 = removed; non-zero = not completed (cancelled, or refused because the game is still running). A
failed network uninstall is reported in a message box and the log, not in the exit code. Inno Setup's first-phase
uninstaller may return before its temporary copy has finished (Inno Setup behaviour).

## 6. Logs

| Log | Where |
|---|---|
| Setup | `%TEMP%\Setup Log yyyy-mm-dd #nnn.txt` (or `/LOG=`); includes the network setup's output |
| Uninstall | `%TEMP%\Uninstall Log yyyy-mm-dd #nnn.txt` (or `/LOG=`) |
| Network setup / uninstall | `%LOCALAPPDATA%\PartyElephant\logs\network-setup.log` of the account running setup |

## 7. Files

| File | Purpose |
|---|---|
| `installer\PartyElephant.iss` | the Inno Setup script (wizard, maintenance page, network setup, closing the game, uninstall) |
| `installer\lang\PartyElephant.en.isl`, `PartyElephant.zh-TW.isl` | our messages (same keys in both) |
| `installer\lang\PartyElephant.zh-TW-for-Hans-UI.isl` | registers the zh-TW text for Simplified-Chinese UIs (see Language) |
| `installer\lang\ChineseTraditional.isl` | official Inno Setup Traditional Chinese translation, unmodified, from `jrsoftware/issrc` `Files/Languages/ChineseTraditional.isl` (commit `6ef3219`, 2026-08-04; Inno Setup 6.7 does not ship it). Translators: GoneTone, Anbang LI, Enfong Tsao, Samuel Lee. Distributed under the Inno Setup license (https://jrsoftware.org/files/is/license.txt: free use incl. commercial; keep the copyright notices; mark modified versions) |
| `installer\wizard-large.bmp` | 410×785 image on the Welcome/Finished pages (Inno Setup keeps the 164:314 aspect and scales it) |
| `installer\wizard-small.bmp` | 160×160 header image on the inner pages (scaled to 58–159 px) |
| `installer\placeholder.ico` | stand-in app icon for `-AllowMissingIcon` builds |
| `installer\make_art.py` | regenerates the three images above: `uv run --no-project --with pillow python -I installer\make_art.py` |
| `installer\stub\StubGame.cs` | placeholder game for `-ServerOnly` builds (shows the install and network-setup status; starts nothing) |

**Art team**: replace `installer\wizard-large.bmp` / `installer\wizard-small.bmp` with any BMP or PNG-in-BMP of the
same aspect (larger is fine: Inno Setup scales; ≥ 410×785 and ≥ 160×160 look sharp up to 250 % DPI). Keep the file
names, or update `WizardImageFile` / `WizardSmallImageFile` in the script.

## 8. Known limitations

- Not code-signed: SmartScreen may show "Windows protected your PC" (More info › Run anyway).
- **Different administrator account** (a standard user typing an admin's password at the UAC prompt): setup and
  uninstall then run as that admin, so the network-setup log, the hotspot-settings restore and the "delete user
  data" question all use **the admin's** `%LOCALAPPDATA%`, not the player's. Inno Setup cannot run programs as the
  original user during uninstall. The game itself restores the hotspot settings whenever it stops normally, so
  this only matters after a crash.
- The cached setup copy roughly doubles the disk use of the setup's size (~75–120 MB); it is what makes Modify/Repair
  work without the original download.
- The uninstaller's exit code does not report a failed network uninstall (Inno Setup has no custom uninstaller codes).

## 9. Manual test checklist (needs the user: UAC prompts, system changes)

Use `dist\PartyElephant-<version>-Setup.exe` (or the `-ServerOnly` one; then step 4 shows the placeholder window).

1. **Wizard look and language**: run the setup → one UAC prompt (publisher "Unknown" is expected: unsigned) →
   festive images on Welcome, small image on the inner pages, Chinese text on a Chinese display language; repeat
   with `/LANG=en`. Setup exe shows the elephant icon in Explorer.
2. **Install**: keep the default folder `C:\Program Files\PartyElephant`; tick the desktop shortcut once.
   The install should end without the "Network setup did not complete" page. Then check:
   - `C:\Windows\System32\drivers\etc\hosts.ics` has the `# BEGIN PartyElephant captive-portal probes` block;
   - `netsh advfirewall firewall show rule name="PartyElephant - captive portal (TCP 80)" verbose` and the
     `WebRTC (UDP 47810-47909)` rule exist, with Program = `C:\Program Files\PartyElephant\server\PartyElephant.Server.exe`
     (the path has a space; this is the first real test of that);
   - `reg query HKLM\SYSTEM\CurrentControlSet\Services\icssvc\Settings /v WifiMaxPeers` = 0x24 (36);
   - `C:\ProgramData\PartyElephant\network-setup.json` exists;
   - the setup log (`%TEMP%\Setup Log …`) contains "Network setup OK".
3. **Shortcuts and icon**: Start menu "派對大象" (Chinese setup) or "Party Elephant" (English setup), and the desktop one, show the elephant icon; Settings
   › Apps › Installed apps lists the same one-language name, version, publisher Ben Hsing, the icon, and offers
   **Modify** and **Uninstall**; the GitHub link opens.
4. **Launch**: from the Start menu; the game runs **not elevated** (Task Manager › Details › Elevated = No for
   PartyElephant.exe and PartyElephant.Server.exe) and does not ask for UAC; its network menu shows the setup as done.
5. **Repair**: with the game running, click **Modify** → maintenance page → Repair → setup offers to close the game
   (Yes) → the game closes on its own within ~20 s (no force prompt) → repair completes. Delete
   `C:\Program Files\PartyElephant\server\PartyElephant.Server.dll` first to see it restored. Settings/saves in
   `%LOCALAPPDATA%\PartyElephant` unchanged; hosts.ics still has exactly one block; still two rules.
6. **Run the setup exe again** (not via Modify): Welcome → maintenance page; choose Remove → the uninstaller starts.
7. **Uninstall, keep data**: Installed apps › Uninstall, with the game running → offered to close it → after removal,
   the "delete your settings…" question defaults to **No** → keep. Then check: `C:\Program Files\PartyElephant` gone,
   shortcuts gone, Installed apps entry gone, hosts.ics block gone (rest of the file intact), both firewall rules
   gone, `WifiMaxPeers` back to its previous state (absent before the first install on this laptop unless set
   earlier), `C:\ProgramData\PartyElephant` gone, `%LOCALAPPDATA%\PartyElephant` still there, Mobile Hotspot settings
   (name, password, band) the user's own.
8. **Uninstall, delete data**: install again, uninstall, answer **Yes** → `%LOCALAPPDATA%\PartyElephant` gone.
9. **Silent**: `…Setup.exe /VERYSILENT /SUPPRESSMSGBOXES /LOG=%TEMP%\pe.log` → exit code 0
   (`echo %ERRORLEVEL%` after `start /wait`); `unins000.exe /VERYSILENT /SUPPRESSMSGBOXES` → user data kept.
10. **Network failure page** (optional): `/NONETSETUP` skips the step (no page); to see the failure page, run setup
    while `hosts.ics` is locked or read-only.
