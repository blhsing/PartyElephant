# (Re)imports the Godot project's assets headless (textures, models, audio → game/.godot/imported) and builds the C#
# assembly, so the game can be run from the command line. Run after adding or changing assets, or on a fresh clone.
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\godot\import.ps1
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\godot\import.ps1 -Timeout 900 -NoBuild
param([int]$Timeout = 600, [switch]$NoBuild)
$ErrorActionPreference = 'Continue'
$Root = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$Game = Join-Path $Root 'game'
$G = Join-Path $env:LOCALAPPDATA 'Programs\Godot_4.7.2_mono\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe'
if (-not (Test-Path $G)) { "Godot console executable not found: $G"; exit 2 }
$mx = New-Object System.Threading.Mutex($false, 'Local\PartyElephantGodotRun')
$held = $false
try {
    try { $held = $mx.WaitOne([TimeSpan]::FromMinutes(30)) } catch [System.Threading.AbandonedMutexException] { $held = $true }
    if (-not $held) { "import.ps1: another Party Elephant Godot run/import is busy; giving up"; exit 3 }
    if (-not $NoBuild) {
        $b = dotnet build (Join-Path $Game 'PartyElephant.Game.csproj') -c Debug -nologo -v q 2>&1 | ForEach-Object { "$_" }
        $errs = @($b | Where-Object { $_ -match ': error ' } | Sort-Object -Unique)
        if ($errs.Count -gt 0) { "BUILD FAILED: $($errs.Count) errors"; $errs | Select-Object -First 30; exit 1 }
        "build ok"
    }
    $log = Join-Path $env:TEMP 'pe_godot_import.log'
    $p = Start-Process -FilePath $G -ArgumentList @('--headless', '--path', "`"$Game`"", '--import') -RedirectStandardOutput $log -RedirectStandardError "$log.err" -PassThru -WindowStyle Hidden
    $null = $p.Handle  # keeps the exit code readable
    if (-not $p.WaitForExit($Timeout * 1000)) { "TIMEOUT after ${Timeout}s - killing pid $($p.Id)"; & taskkill.exe /PID $p.Id /T /F | Out-Null; exit 4 }
    "import exit=$($p.ExitCode)  log: $log"
    $lines = @(Get-Content $log, "$log.err" -Encoding UTF8 -ErrorAction SilentlyContinue)
    $bad = @($lines | Where-Object { $_ -match 'ERROR|Error importing|Failed' })
    if ($bad.Count) { "--- problems ($($bad.Count)) ---"; $bad | Group-Object | Sort-Object Count -Descending | Select-Object -First 30 | ForEach-Object { "{0,4} x {1}" -f $_.Count, $_.Name.Trim() } }
    else { "no import errors" }
}
finally { if ($held) { $mx.ReleaseMutex() }; $mx.Dispose() }
