# Party Elephant: quick update of the INSTALLED game on this computer for everyday changes. Pure ASCII.
#
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\quick-update.ps1 [-SkipServer] [-Wait] [-InstallDir <dir>]
#
# Builds build\app without the installer (tools\build.ps1 -NoInstaller, about 20 s) and copies only the files that
# changed into the installation (one elevated robocopy, no installer, no network setup), so a small game change is
# on the TV in well under a minute instead of a full ~3-minute install.
#
# Use the full installer instead (tools\build.ps1, then run dist\PartyElephant-<version>-Setup.exe) for releases,
# for a first install, and whenever the network setup (src\PartyElephant.Net, installer\, setup\) changed: the
# quick update never re-runs the elevated network setup and never touches the uninstaller or the setup folder.
#
#   -SkipServer  reuse build\server (otherwise the server is rebuilt only when src\ changed since the last build)
#   -Wait        if the game is running, wait for it to close instead of stopping with an error
#   -InstallDir  where the game is installed (default: from the uninstall registry key, else Program Files)

param(
    [switch]$SkipServer,
    [switch]$Wait,
    [string]$InstallDir = ''
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$app = Join-Path $root 'build\app'
function Step([string]$m) { Write-Host ("[{0:HH:mm:ss}] {1}" -f (Get-Date), $m) -ForegroundColor Cyan }
function Fail([string]$m) { Write-Host "QUICK UPDATE FAILED: $m" -ForegroundColor Red; exit 1 }

# ---- where the game is installed (Inno Setup's uninstall key for the fixed AppId)
if ($InstallDir -eq '') {
    $id = '{CB83B92F-AC00-4F82-AF93-DA79CD2A5041}_is1'
    foreach ($p in "HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall\$id",
                   "HKLM:\Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\$id",
                   "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\$id") {
        if (Test-Path -LiteralPath $p) {
            $loc = (Get-ItemProperty -LiteralPath $p -ErrorAction SilentlyContinue).InstallLocation
            if ($loc) { $InstallDir = $loc.TrimEnd('\'); break }
        }
    }
    if ($InstallDir -eq '') { $InstallDir = Join-Path $env:ProgramFiles 'PartyElephant' }
}
if (-not (Test-Path -LiteralPath (Join-Path $InstallDir 'PartyElephant.exe'))) {
    Fail "no installed game in $InstallDir (install it once with the full installer, or pass -InstallDir)"
}
Step "installed game: $InstallDir"

# ---- rebuild the server only when its sources changed since the last build
$serverExe = Join-Path $root 'build\server\PartyElephant.Server.exe'
if (-not $SkipServer -and (Test-Path -LiteralPath $serverExe)) {
    $built = (Get-Item -LiteralPath $serverExe).LastWriteTimeUtc
    $newer = Get-ChildItem -LiteralPath (Join-Path $root 'src') -Recurse -File -Include *.cs, *.csproj, *.json -ErrorAction SilentlyContinue |
        Where-Object { $_.FullName -notmatch '\\(bin|obj)\\' -and $_.FullName -notmatch 'PartyElephant\.Cloud' -and $_.LastWriteTimeUtc -gt $built } |
        Select-Object -First 1
    if (-not $newer) { $SkipServer = $true; Step 'server: no source changes since the last build, reusing build\server' }
}

# ---- build (no installer)
$buildArgs = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $PSScriptRoot 'build.ps1'), '-NoInstaller')
if ($SkipServer) { $buildArgs += '-SkipServer' }
& powershell @buildArgs
if ($LASTEXITCODE -ne 0) { Fail "build failed ($LASTEXITCODE)" }
if (-not (Test-Path -LiteralPath (Join-Path $app 'PartyElephant.exe'))) { Fail "no $app\PartyElephant.exe after the build" }

# ---- the game must be closed (its files are in use while it runs)
function Running { @(Get-Process -Name 'PartyElephant', 'PartyElephant.Server' -ErrorAction SilentlyContinue |
        Where-Object { $_.Path -and $_.Path.StartsWith($InstallDir, [StringComparison]::OrdinalIgnoreCase) }) }
if ((Running).Count -gt 0) {
    if (-not $Wait) { Fail 'the installed game is running: close it and run again (or use -Wait)' }
    Step 'waiting for the game to close...'
    while ((Running).Count -gt 0) { Start-Sleep -Seconds 3 }
    Start-Sleep -Seconds 2
}

# ---- copy only what changed (elevated: Program Files). Never touches the uninstaller or the setup folder.
Step "copying changed files into $InstallDir (one elevation prompt)"
$log = Join-Path $env:TEMP 'pe_quick_update_robocopy.log'
$cmd = "robocopy '$app' '$InstallDir' /E /R:2 /W:1 /NP /NDL /XF unins*.* /XD setup /LOG:'$log'; exit `$LASTEXITCODE"
# passed encoded: a plain -Command argument loses its quotes on the way, and "Program Files" splits at the space
$enc = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($cmd))
$p = Start-Process -FilePath 'powershell' -ArgumentList @('-NoProfile', '-EncodedCommand', $enc) -Verb RunAs -Wait -PassThru -WindowStyle Hidden
# robocopy: 0 nothing to copy, 1 copied, 2/3 extra files present (fine); 8 or more = failures
if ($p.ExitCode -ge 8) { Get-Content -LiteralPath $log -Tail 20 -ErrorAction SilentlyContinue; Fail "robocopy failed ($($p.ExitCode)); see $log" }
$copied = @(Select-String -LiteralPath $log -Pattern '^\s+(New File|Newer|Older|Changed)\s' -ErrorAction SilentlyContinue).Count
Step "done: $copied file(s) updated (robocopy exit $($p.ExitCode)); start the game to try it"
