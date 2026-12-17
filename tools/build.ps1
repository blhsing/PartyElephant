# Party Elephant: one-command release build. Pure ASCII (Windows PowerShell 5.1 and PowerShell 7).
#
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\build.ps1 [-ServerOnly] [-AllowMissingIcon] [-NoGiftPrice]
#       [-SkipServer] [-SkipGame] [-NoInstaller] [-GodotTimeoutMinutes 30]
#
# Steps (all output under build\ and dist\, both git-ignored):
#   1. icon      game\assets\branding\app.ico (missing -> error, or installer\placeholder.ico with -AllowMissingIcon)
#   2. server    snapshot src\PartyElephant.{Core,Net,Server} into build\src (so publishing never touches the obj\
#                folders other engineers build into), then publish self-contained win-x64 into build\server with the
#                icon and version stamped; sanity check: `--pe-net-setup` must answer (exit 2) without starting the
#                server, because the installer runs that switch elevated.
#   3. game      Godot console exe: --headless --import, then --export-release "Windows Desktop" into
#                build\game\PartyElephant.exe (needs game\export_presets.cfg with that preset). With the preset's shader baker on
#                the export runs with the Vulkan driver instead of --headless (the baker needs the GPU).
#                -ServerOnly: no Godot; a small placeholder PartyElephant.exe (installer\stub\StubGame.cs) instead.
#   4. app       build\app = game export + server\ + PartyElephant.ico  (= the install layout, docs\ARCHITECTURE.md)
#   5. installer ISCC installer\PartyElephant.iss -> dist\PartyElephant-<version>-Setup.exe
#                (-ServerOnly: dist\PartyElephant-<version>-ServerOnly-Setup.exe, so a test build is never mistaken
#                for a release).
# Version: tools\version.txt. Tool locations can be overridden with $env:PE_ISCC, $env:PE_GODOT, $env:PE_RCEDIT.
[CmdletBinding()]
param(
    [switch]$ServerOnly,
    [switch]$AllowMissingIcon,
    [switch]$SkipServer,
    [switch]$SkipGame,
    [switch]$NoInstaller,
    [switch]$NoGiftPrice,
    [int]$GodotTimeoutMinutes = 30
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$build = Join-Path $root 'build'
$dist = Join-Path $root 'dist'
$logs = Join-Path $build 'logs'
$t0 = Get-Date

function Step([string]$m) { Write-Host ("[{0:HH:mm:ss}] {1}" -f (Get-Date), $m) -ForegroundColor Cyan }
function Fail([string]$m) { Write-Host "BUILD FAILED: $m" -ForegroundColor Red; exit 1 }
function FirstExisting([string[]]$candidates) {
    foreach ($c in $candidates) { if ($c -and (Test-Path -LiteralPath $c)) { return $c } }
    return $null
}
function Reset-Dir([string]$p) {
    if (Test-Path -LiteralPath $p) { Remove-Item -LiteralPath $p -Recurse -Force }
    New-Item -ItemType Directory -Force -Path $p | Out-Null
}
# Runs a tool with a timeout, stdout/stderr to log files; kills only the process it started (by PID) on timeout.
function Invoke-Tool([string]$exe, [string[]]$argv, [string]$logName, [int]$timeoutSec, [string]$cwd = $root) {
    $out = Join-Path $logs "$logName.out.log"; $err = Join-Path $logs "$logName.err.log"
    $quoted = $argv | ForEach-Object { if ($_ -match '[\s"]') { '"' + ($_ -replace '"', '\"') + '"' } else { $_ } }
    $p = Start-Process -FilePath $exe -ArgumentList ($quoted -join ' ') -WorkingDirectory $cwd -NoNewWindow -PassThru `
        -RedirectStandardOutput $out -RedirectStandardError $err
    $null = $p.Handle  # keeps the exit code available after exit (PS 5.1)
    if (-not $p.WaitForExit($timeoutSec * 1000)) {
        Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue
        Fail "$logName timed out after $timeoutSec s (killed PID $($p.Id)); see $out"
    }
    $p.WaitForExit()
    return $p.ExitCode
}

# ------------------------------------------------------------------ version and tools
$verFile = Join-Path $root 'tools\version.txt'
if (-not (Test-Path -LiteralPath $verFile)) { Fail "missing tools\version.txt" }
$version = (Get-Content -LiteralPath $verFile -Raw).Trim()
if ($version -notmatch '^\d+\.\d+\.\d+(\.\d+)?$') { Fail "tools\version.txt must be like 1.2.3 (got '$version')" }

$iscc = FirstExisting @($env:PE_ISCC, "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe")
$godot = FirstExisting @($env:PE_GODOT,
    "$env:LOCALAPPDATA\Programs\Godot_4.7.2_mono\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe")
$rcedit = FirstExisting @($env:PE_RCEDIT,
    "$env:LOCALAPPDATA\Packages\Claude_pzs8sxrjxfjjc\LocalCache\Local\AshenAbyssTools\rcedit\rcedit-x64.exe")
$csc = FirstExisting @("$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe", "$env:WINDIR\Microsoft.NET\Framework\v4.0.30319\csc.exe")
if (-not $NoInstaller -and -not $iscc) { Fail 'ISCC.exe (Inno Setup 6.7+) not found; set $env:PE_ISCC' }
New-Item -ItemType Directory -Force -Path $build, $logs | Out-Null
Step "Party Elephant $version  ($(if ($ServerOnly) { 'server only, stub game' } else { 'full' }))"

# ------------------------------------------------------------------ 1. icon
$icon = Join-Path $root 'game\assets\branding\app.ico'
$placeholder = $false
if (-not (Test-Path -LiteralPath $icon)) {
    if (-not $AllowMissingIcon) {
        Fail ("the app icon game\assets\branding\app.ico does not exist yet (the art director provides it). " +
              "Pass -AllowMissingIcon to build with the placeholder icon installer\placeholder.ico.")
    }
    $icon = Join-Path $root 'installer\placeholder.ico'
    $placeholder = $true
    Write-Warning "game\assets\branding\app.ico is missing: using the PLACEHOLDER icon $icon"
}

# ------------------------------------------------------------------ source snapshot
# The server publish and the Godot export (which builds game\*.csproj and its reference to src\PartyElephant.Core)
# run on a copy in build\snap, with the repo's relative layout, so the build never writes into the bin\/obj\/.godot\
# folders other engineers are building into, and builds one consistent moment of the sources.
# robocopy /MIR /XD leaves the excluded folders in the copy alone, so the snapshot's .godot import cache and obj\
# folders survive between builds (incremental).
$snap = Join-Path $build 'snap'
$needGame = -not $SkipGame -and -not $ServerOnly
if (-not $SkipServer -or $needGame) {
    Step 'sources: snapshot -> build\snap'
    $items = @('src\PartyElephant.Core', 'src\PartyElephant.Net', 'src\PartyElephant.Server')
    if ($needGame) { $items += 'game' }
    foreach ($item in $items) {
        & robocopy (Join-Path $root $item) (Join-Path $snap $item) /MIR /XD bin obj .godot /NFL /NDL /NJH /NJS /NP /R:1 /W:1 | Out-Null
        if ($LASTEXITCODE -ge 8) { Fail "robocopy of $item failed ($LASTEXITCODE)" }
    }
}

# ------------------------------------------------------------------ 2. server
$serverOut = Join-Path $build 'server'
$serverExe = Join-Path $serverOut 'PartyElephant.Server.exe'
if ($SkipServer) {
    if (-not (Test-Path -LiteralPath $serverExe)) { Fail "-SkipServer but $serverExe does not exist" }
    Step "server: reusing $serverOut"
} else {
    $srcSnap = Join-Path $snap 'src'
    Step 'server: dotnet publish (self-contained win-x64)'
    Reset-Dir $serverOut
    $csproj = Join-Path $srcSnap 'PartyElephant.Server\PartyElephant.Server.csproj'
    $code = Invoke-Tool 'dotnet' @('publish', $csproj, '-c', 'Release', '-r', 'win-x64', '--self-contained', 'true',
        '-o', $serverOut, '-nologo', "-p:ApplicationIcon=$icon", "-p:Version=$version", '-p:Company=Ben Hsing',
        '-p:Product=Party Elephant', '-p:Copyright=Copyright (C) 2026 Ben Hsing', '-p:DebugType=None',
        '-p:DebugSymbols=false', '-p:IncludeSourceRevisionInInformationalVersion=false',
        '-p:SatelliteResourceLanguages=en%3Bzh-Hant') 'dotnet-publish' 900
    if ($code -ne 0) { Get-Content (Join-Path $logs 'dotnet-publish.out.log') -Tail 30; Fail "dotnet publish failed ($code)" }
    if (-not (Test-Path -LiteralPath $serverExe)) { Fail "publish did not produce $serverExe" }
}
# Auto-crop model (docs\MODELS.md): fetched + SHA-256 verified into models\ (git-ignored), shipped as server\models\.
Step 'server: models (tools\fetch-models.ps1) -> build\server\models'
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'tools\fetch-models.ps1')
if ($LASTEXITCODE -ne 0) { Fail "tools\fetch-models.ps1 failed ($LASTEXITCODE)" }
& robocopy (Join-Path $root 'models') (Join-Path $serverOut 'models') *.onnx /NFL /NDL /NJH /NJS /NP /R:1 /W:1 | Out-Null
if ($LASTEXITCODE -ge 8) { Fail "copying models\ failed ($LASTEXITCODE)" }

# AI gift prices (docs\GIFT_PRICE_PLAN.md): the server runs tools\gift-price\price.mjs with a portable Node, and the script
# runs the codex.exe of @openai/codex-sdk with this Windows user's Codex login (~\.codex). Shipped as server\gift-price\ with
# the repo layout mirrored (node.exe, tools\gift-price\*, tools\codex-driver\node_modules\@openai\codex-win32-x64\vendor\...),
# so the script finds codex.exe as it does in the repo. Missing pieces only warn: the server's start-up check then turns
# prices off for the game (host note on the TV). -NoGiftPrice leaves the bundle out (about 470 MB unpacked).
if ($NoGiftPrice) { Step 'server: gift price bundle skipped (-NoGiftPrice)' }
else {
    Step 'server: gift price bundle (portable Node + tools\gift-price + codex.exe) -> build\server\gift-price'
    $gp = Join-Path $serverOut 'gift-price'
    # a git worktree (.claude\worktrees\x) has no .local and no node_modules: the main checkout's
    $bases = @($root)
    if ($root -match '^(.*)[\\/]\.claude[\\/]worktrees[\\/][^\\/]+$') { $bases += $Matches[1] }
    $node = $null; $vendor = $null
    foreach ($b in $bases) {
        if (-not $node -and (Test-Path -LiteralPath (Join-Path $b '.local\tools'))) {
            $node = Get-ChildItem -LiteralPath (Join-Path $b '.local\tools') -Directory -Filter 'node-v*-win-x64' -ErrorAction SilentlyContinue |
                Sort-Object Name -Descending | ForEach-Object { Join-Path $_.FullName 'node.exe' } | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
        }
        $v = Join-Path $b 'tools\codex-driver\node_modules\@openai\codex-win32-x64\vendor\x86_64-pc-windows-msvc'
        if (-not $vendor -and (Test-Path -LiteralPath (Join-Path $v 'bin\codex.exe'))) { $vendor = $v }
    }
    $script = Join-Path $root 'tools\gift-price\price.mjs'
    if (-not $node -or -not $vendor -or -not (Test-Path -LiteralPath $script)) {
        Write-Warning ("gift price bundle incomplete (node: {0}, codex.exe: {1}, price.mjs: {2}): AI prices will be off on this install" -f `
            [bool]$node, [bool]$vendor, (Test-Path -LiteralPath $script))
    } else {
        Reset-Dir $gp
        Copy-Item -LiteralPath $node -Destination (Join-Path $gp 'node.exe') -Force
        $gpScripts = Join-Path $gp 'tools\gift-price'
        New-Item -ItemType Directory -Force -Path $gpScripts | Out-Null
        foreach ($f in 'price.mjs', 'prompt.md', 'schema.json') { Copy-Item -LiteralPath (Join-Path $root "tools\gift-price\$f") -Destination $gpScripts -Force }
        $gpVendor = Join-Path $gp 'tools\codex-driver\node_modules\@openai\codex-win32-x64\vendor\x86_64-pc-windows-msvc'
        & robocopy $vendor $gpVendor /E /XD voice /NFL /NDL /NJH /NJS /NP /R:1 /W:1 | Out-Null
        if ($LASTEXITCODE -ge 8) { Fail "copying codex.exe failed ($LASTEXITCODE)" }
        $mb = (Get-ChildItem -LiteralPath $gp -Recurse -File | Measure-Object Length -Sum).Sum / 1MB
        Write-Host ("  node {0}, codex {1}, {2:N0} MB" -f $node, (Join-Path $vendor 'bin\codex.exe'), $mb)
    }
}
# Safety: the installer runs `--pe-net-setup install` elevated. A server that does not handle the switch first thing
# would start the whole game server (hotspot, port 80) and the installer would wait forever. Usage = exit 2.
Step 'server: checking that --pe-net-setup is handled before startup'
$code = Invoke-Tool $serverExe @('--pe-net-setup') 'server-switch-check' 60 $serverOut
if ($code -ne 2) { Fail "PartyElephant.Server.exe --pe-net-setup returned $code (expected 2 = usage); see build\logs\server-switch-check.out.log" }

# ------------------------------------------------------------------ 3. game
$gameOut = Join-Path $build 'game'
$gameExe = Join-Path $gameOut 'PartyElephant.exe'
if ($SkipGame) {
    if (-not (Test-Path -LiteralPath $gameExe)) { Fail "-SkipGame but $gameExe does not exist" }
    Step "game: reusing $gameOut"
} elseif ($ServerOnly) {
    Step 'game: compiling the placeholder PartyElephant.exe (-ServerOnly)'
    if (-not $csc) { Fail 'the .NET Framework compiler csc.exe was not found (needed for the -ServerOnly stub)' }
    Reset-Dir $gameOut
    $out = & $csc /nologo /target:winexe /codepage:65001 /optimize+ "/win32icon:$icon" "/out:$gameExe" `
        /r:System.Windows.Forms.dll /r:System.Drawing.dll (Join-Path $root 'installer\stub\StubGame.cs') 2>&1
    if ($LASTEXITCODE -ne 0) { $out; Fail "stub compile failed ($LASTEXITCODE)" }
} else {
    $presets = Join-Path $root 'game\export_presets.cfg'
    if (-not (Test-Path -LiteralPath $presets)) {
        Fail ("game\export_presets.cfg does not exist yet (the Godot game is not set up for export). " +
              "Use -ServerOnly for a test installer with a placeholder game.")
    }
    $presetText = Get-Content -LiteralPath $presets -Raw
    if ($presetText -notmatch 'name="Windows Desktop"') { Fail 'game\export_presets.cfg has no preset named "Windows Desktop"' }
    if (-not $godot) { Fail 'Godot 4.7.2 .NET console exe not found; set $env:PE_GODOT' }
    Reset-Dir $gameOut
    $gameDir = Join-Path $snap 'game'
    # Godot's .NET export needs a .sln next to the project (named after [dotnet] project/assembly_name). If the repo
    # has none, create one in the snapshot only.
    if (-not (Get-ChildItem -LiteralPath $gameDir -Filter '*.sln' -File) -and ($gameProj = Get-ChildItem -LiteralPath $gameDir -Filter '*.csproj' -File | Select-Object -First 1)) {
        $asm = if ((Get-Content -LiteralPath (Join-Path $gameDir 'project.godot') -Raw) -match 'project/assembly_name="([^"]+)"') { $Matches[1] } else { $gameProj.BaseName }
        Write-Warning "game\ has no $asm.sln (Godot needs it to export C#): generating one in build\snap\game only"
        $null = & dotnet new sln -n $asm --format sln -o $gameDir 2>&1
        $null = & dotnet sln (Join-Path $gameDir "$asm.sln") add $gameProj.FullName 2>&1
        if ($LASTEXITCODE -ne 0) { Fail "could not generate $asm.sln in the snapshot" }
    }
    # The kept import cache's file-system cache remembers each file's UID; when a tool rewrote a .import with a new UID the scan
    # trusted the old one, so uid_cache.bin (exported into the .pck) missed the new UIDs and the installed game printed ~180
    # "invalid UID" warnings, each with a C# backtrace, while building the Pop scene. Without it the import rescans every UID
    # (seconds; nothing is re-imported).
    Get-ChildItem (Join-Path $gameDir '.godot\editor') -Filter 'filesystem_cache*' -ErrorAction SilentlyContinue | Remove-Item -Force -ErrorAction SilentlyContinue
    Step 'game: Godot import (headless)'
    $code = Invoke-Tool $godot @('--headless', '--path', $gameDir, '--import') 'godot-import' ($GodotTimeoutMinutes * 60)
    if ($code -ne 0) { Get-Content (Join-Path $logs 'godot-import.err.log') -Tail 30; Fail "Godot import failed ($code)" }
    # The shader baker (preset option shader_baker/enabled) compiles the engine's and the project's shaders into the .pck, so a new
    # build does not compile them on the player's first run. It needs the GPU: a --headless export skips it ("Godot cannot access the
    # GPU when running in headless mode"), so a baking export runs with the Vulkan driver (the editor window shows briefly).
    $bake = $presetText -match 'shader_baker/enabled\s*=\s*true'
    $exportArgs = if ($bake) { @('--rendering-driver', 'vulkan', '--audio-driver', 'Dummy', '--path', $gameDir) } else { @('--headless', '--path', $gameDir) }
    Step ('game: Godot export "Windows Desktop"' + $(if ($bake) { ' (shader baker on: Vulkan, not headless)' } else { ' (headless)' }))
    $code = Invoke-Tool $godot ($exportArgs + @('--export-release', 'Windows Desktop', $gameExe)) 'godot-export' ($GodotTimeoutMinutes * 60)
    if ($code -ne 0 -or -not (Test-Path -LiteralPath $gameExe)) {
        Get-Content (Join-Path $logs 'godot-export.err.log') -Tail 40
        Fail "Godot export failed ($code); see build\logs\godot-export.*.log"
    }
    # Godot exits 0 even when the C# part of the export fails; the game then has no scripts. Catch that.
    $exportLog = (Get-Content (Join-Path $logs 'godot-export.out.log'), (Join-Path $logs 'godot-export.err.log') -ErrorAction SilentlyContinue) -join "`n"
    if ($bake -and $exportLog -notmatch 'baking_shaders') {
        Fail 'the shader baker did not run during the export (no "baking_shaders" step in build\logs\godot-export.out.log)'
    }
    $dotnetErrors = $exportLog -split "`n" | Where-Object { $_ -match 'ERROR: .*(Export \.NET|\.NET Project|solution file|Build failed|dotnet)' } | Select-Object -Unique
    if (Get-ChildItem -LiteralPath $gameDir -Filter '*.csproj' -File) {
        if ($dotnetErrors -or -not (Get-ChildItem -LiteralPath $gameOut -Directory -Filter 'data_*')) {
            $dotnetErrors | Select-Object -First 5 | ForEach-Object { Write-Host "  $_" }
            Fail ("the Godot export has no .NET assemblies (no build\game\data_*\ folder or .NET export errors): " +
                  "the game's C# was not built. See build\logs\godot-export.*.log")
        }
    }
    # The export preset brands the exe (icon, product name). Stamp what it cannot track: the version from
    # tools\version.txt and the company; the icon only if the preset sets none. Never when the .pck is embedded in
    # the exe (editing its resources would break it).
    if ($presetText -match 'binary_format/embed_pck\s*=\s*true') {
        Write-Warning 'embed_pck=true: not stamping the game exe; set the icon/version in the export preset instead'
    } elseif ($rcedit) {
        Step 'game: stamping version (and icon if the preset has none) on PartyElephant.exe (rcedit)'
        $stamp = @($gameExe, '--set-file-version', $version, '--set-product-version', $version,
            '--set-version-string', 'CompanyName', 'Ben Hsing', '--set-version-string', 'LegalCopyright', 'Copyright (C) 2026 Ben Hsing')
        if ($presetText -notmatch 'application/icon="res://[^"]+"') { $stamp += @('--set-icon', $icon) }
        $out = & $rcedit @stamp 2>&1
        if ($LASTEXITCODE -ne 0) { $out; Fail "rcedit failed ($LASTEXITCODE)" }
    } else {
        Write-Warning 'rcedit not found: the game exe keeps the version from the export preset'
    }
}

# ------------------------------------------------------------------ 4. app folder (= install layout)
Step 'app: assembling build\app'
$app = Join-Path $build 'app'
Reset-Dir $app
Copy-Item -Path (Join-Path $gameOut '*') -Destination $app -Recurse -Force
Copy-Item -LiteralPath $serverOut -Destination (Join-Path $app 'server') -Recurse -Force
Copy-Item -LiteralPath $icon -Destination (Join-Path $app 'PartyElephant.ico') -Force
$appBytes = (Get-ChildItem -LiteralPath $app -Recurse -File | Measure-Object Length -Sum).Sum
Write-Host ("  {0:N0} files, {1:N1} MB" -f (Get-ChildItem -LiteralPath $app -Recurse -File).Count, ($appBytes / 1MB))

# ------------------------------------------------------------------ 5. installer
if ($NoInstaller) { Step 'installer: skipped (-NoInstaller)'; exit 0 }
$base = if ($ServerOnly) { "PartyElephant-$version-ServerOnly-Setup" } else { "PartyElephant-$version-Setup" }
New-Item -ItemType Directory -Force -Path $dist | Out-Null
Step "installer: ISCC -> dist\$base.exe"
$stub = if ($ServerOnly) { '1' } else { '0' }
$code = Invoke-Tool $iscc @('/Q', "/DAppVer=$version", "/DAppSrc=$app", "/DIconFile=$icon", "/DOutDir=$dist",
    "/DOutBase=$base", "/DStubGame=$stub", (Join-Path $root 'installer\PartyElephant.iss')) 'iscc' 1800
if ($code -ne 0) {
    Get-Content (Join-Path $logs 'iscc.out.log'), (Join-Path $logs 'iscc.err.log') -ErrorAction SilentlyContinue | Select-Object -Last 30
    Fail "ISCC failed ($code)"
}
$setup = Join-Path $dist "$base.exe"
$hash = (Get-FileHash -LiteralPath $setup -Algorithm SHA256).Hash.ToLowerInvariant()
Write-Host ''
Write-Host ("built   {0}" -f $setup) -ForegroundColor Green
Write-Host ("size    {0:N0} bytes ({1:N1} MB)" -f (Get-Item -LiteralPath $setup).Length, ((Get-Item -LiteralPath $setup).Length / 1MB))
Write-Host ("sha256  {0}" -f $hash)
if ($placeholder) { Write-Warning 'built with the PLACEHOLDER icon (game\assets\branding\app.ico was missing)' }
if ($ServerOnly) { Write-Warning 'TEST BUILD: the game is a placeholder (-ServerOnly)' }
Write-Host ("done in {0:N0} s" -f ((Get-Date) - $t0).TotalSeconds)
