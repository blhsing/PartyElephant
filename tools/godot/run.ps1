# Builds and runs the Godot game for a test session, then summarises its log. One run at a time (named mutex).
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\godot\run.ps1 -GameArgs "--win --mute --dev --bots 8 --autoplay --shot-dir=C:\tmp\pe_shots" -Timeout 600
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\godot\run.ps1 -GameArgs "--win --dev --bots 4 --shot=C:\tmp\a.png --shot-at=8,15 --quit-at=16"
# Pass ALL game switches as ONE string (list: docs/ARCHITECTURE.md §5). Defaults for test runs, so the user's real
# data is never touched: --data %TEMP%\pe_godot_data (unless -RealData or --data is given) and --fresh (unless
# -KeepSave). The server is built privately into %TEMP%\pe_godot_server and passed as PE_SERVER_EXE (unless
# -NoServerBuild or PE_SERVER_EXE is already set); the Azure link is disabled (Transport__EnableCloud=false) unless -Cloud.
# The game is killed after -Timeout seconds; the server dies with it (job object) and is checked afterwards.
# -Without Screens,Ui,Minigames runs a private snapshot (%TEMP%\pe_godot_snap\game, import cache kept between runs)
# without those game\src folders: to test the spine + debug screens while someone else's work there does not compile.
param([string[]]$GameArgs = @(), [int]$Timeout = 180, [switch]$NoBuild, [switch]$NoServerBuild, [switch]$Headless,
      [switch]$RealData, [switch]$KeepSave, [switch]$Cloud, [int]$MaxLines = 40, [string]$Tag = 'run', [string]$EngineArgs = '',
      [string[]]$Without = @())
$ErrorActionPreference = 'Continue'
$Root = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$Game = Join-Path $Root 'game'
if ($Without.Count -eq 1 -and $Without[0] -match ',') { $Without = $Without[0].Split(',') }
if ($Without.Count -gt 0) {
    $snap = Join-Path $env:TEMP 'pe_godot_snap'
    $xd = @('bin', 'obj') + ($Without | ForEach-Object { Join-Path $Game "src\$($_.Trim())" })
    & robocopy.exe $Game (Join-Path $snap 'game') /MIR /XD @xd /XD (Join-Path $Game '.godot') /NFL /NDL /NJH /NJS /NP | Out-Null
    if (-not (Test-Path (Join-Path $snap 'game\.godot'))) { & robocopy.exe (Join-Path $Game '.godot') (Join-Path $snap 'game\.godot') /E /NFL /NDL /NJH /NJS /NP | Out-Null }
    & robocopy.exe (Join-Path $Root 'src\PartyElephant.Core') (Join-Path $snap 'src\PartyElephant.Core') /MIR /XD bin obj /NFL /NDL /NJH /NJS /NP | Out-Null
    $Game = Join-Path $snap 'game'
    "snapshot without [$($Without -join ', ')]: $Game"
}
if ($GameArgs.Count -eq 1 -and $GameArgs[0].Contains(' ')) { $GameArgs = $GameArgs[0].Trim() -split '\s+' }
$G = Join-Path $env:LOCALAPPDATA 'Programs\Godot_4.7.2_mono\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe'
function Trim-Line($s) { if ($s.Length -gt 260) { $s.Substring(0, 260) + ' ...' } else { $s } }
$mx = New-Object System.Threading.Mutex($false, 'Local\PartyElephantGodotRun')
$held = $false
try {
    try { $held = $mx.WaitOne([TimeSpan]::FromMinutes(30)) } catch [System.Threading.AbandonedMutexException] { $held = $true }
    if (-not $held) { "run.ps1: another Party Elephant Godot run is busy; giving up"; exit 3 }

    if (-not $NoServerBuild -and -not $env:PE_SERVER_EXE) {
        $srvOut = Join-Path $env:TEMP 'pe_godot_server'
        $b = dotnet build (Join-Path $Root 'src\PartyElephant.Server') -c Debug -nologo -v q -o $srvOut 2>&1 | ForEach-Object { "$_" }
        $errs = @($b | Where-Object { $_ -match ': error ' } | Sort-Object -Unique)
        if ($errs.Count -gt 0) { "SERVER BUILD FAILED: $($errs.Count) errors"; $errs | Select-Object -First 20; exit 1 }
        $env:PE_SERVER_EXE = Join-Path $srvOut 'PartyElephant.Server.exe'
        "server build ok ($env:PE_SERVER_EXE)"
    }
    if (-not $Cloud) { $env:Transport__EnableCloud = 'false' }
    if (-not $NoBuild) {
        $b = dotnet build (Join-Path $Game 'PartyElephant.Game.csproj') -c Debug -nologo -v q 2>&1 | ForEach-Object { "$_" }
        $errs = @($b | Where-Object { $_ -match ': error ' } | Sort-Object -Unique)
        if ($errs.Count -gt 0) { "GAME BUILD FAILED: $($errs.Count) errors"; $errs | Select-Object -First 30; exit 1 }
        "game build ok"
    }

    $dataDir = $null
    for ($i = 0; $i -lt $GameArgs.Count; $i++) {
        if ($GameArgs[$i] -like '--data=*') { $dataDir = $GameArgs[$i].Substring(7) }
        elseif ($GameArgs[$i] -eq '--data' -and $i + 1 -lt $GameArgs.Count) { $dataDir = $GameArgs[$i + 1] }
    }
    if (-not $dataDir -and -not $RealData) { $dataDir = Join-Path $env:TEMP 'pe_godot_data'; $GameArgs += "--data=$dataDir" }
    if (-not $KeepSave -and -not ($GameArgs -contains '--fresh')) { $GameArgs += '--fresh' }
    $logDir = if ($dataDir) { Join-Path $dataDir 'logs' } else { Join-Path $env:LOCALAPPDATA 'PartyElephant\logs' }

    $before = Get-Date
    $out = Join-Path $env:TEMP "pe_godot_${Tag}_out.txt"; $err = Join-Path $env:TEMP "pe_godot_${Tag}_err.txt"
    $a = @('--path', "`"$Game`"")
    # --win must be a window from the first frame (the project default is fullscreen): engine flags override it at launch.
    if ($GameArgs -contains '--win') { $a += '--windowed', '--resolution', '1600x900', '--position', '160,90' }
    if ($Headless) { $a += '--headless' }
    if ($EngineArgs.Trim().Length -gt 0) { $a += ($EngineArgs.Trim() -split '\s+') }
    if ($GameArgs.Count -gt 0) { $a += '--'; $a += ($GameArgs | ForEach-Object { if ($_ -match '\s') { "`"$_`"" } else { $_ } }) }
    "starting: godot $($a -join ' ')"
    $p = Start-Process -FilePath $G -ArgumentList $a -RedirectStandardOutput $out -RedirectStandardError $err -PassThru -WindowStyle Hidden
    $null = $p.Handle  # keeps the exit code readable
    $sw = [Diagnostics.Stopwatch]::StartNew()
    if (-not $p.WaitForExit($Timeout * 1000)) {
        "TIMEOUT after ${Timeout}s - killing game pid $($p.Id)"
        & taskkill.exe /PID $p.Id /T /F 2>&1 | Out-Null
        Start-Sleep -Milliseconds 800
    }
    "exit=$($p.ExitCode) seconds=$([int]$sw.Elapsed.TotalSeconds)"

    $log = Get-ChildItem $logDir -Filter 'game_*.log' -ErrorAction SilentlyContinue | Where-Object { $_.LastWriteTime -ge $before.AddSeconds(-2) } | Sort-Object LastWriteTime -Descending | Select-Object -First 1
    if ($log) {
        $lines = Get-Content $log.FullName -Encoding UTF8
        # the server child must be gone (job object); kill it by its own pid if not
        $spids = @($lines | Where-Object { $_ -match 'server pid (\d+) \(' } | ForEach-Object { [int]([regex]::Match($_, 'server pid (\d+)').Groups[1].Value) } | Select-Object -Unique)
        foreach ($spid in $spids) {
            $sp = Get-Process -Id $spid -ErrorAction SilentlyContinue
            if (-not $sp) { "server pid ${spid}: gone (ok)" }
            elseif ($sp.ProcessName -like 'PartyElephant.Server*' -or $sp.ProcessName -eq 'dotnet') { "WARNING: server pid $spid still running - killing it"; & taskkill.exe /PID $spid /T /F 2>&1 | Out-Null }
        }
        $e = @($lines | Where-Object { $_ -match '^\s*[\d.]+ ERR ' }); $w = @($lines | Where-Object { $_ -match '^\s*[\d.]+ WRN ' })
        "log: $($log.FullName)  lines=$($lines.Count)  ERR=$($e.Count)  WRN=$($w.Count)"
        if ($e.Count) { "--- distinct errors (count x message) ---"; $e | ForEach-Object { ($_ -replace '^\s*[\d.]+ ERR ', '') } | Group-Object | Sort-Object Count -Descending | Select-Object -First $MaxLines | ForEach-Object { Trim-Line ("{0,4} x {1}" -f $_.Count, $_.Name) } }
        if ($w.Count) { "--- distinct warnings ---"; $w | ForEach-Object { ($_ -replace '^\s*[\d.]+ WRN ', '') } | Group-Object | Sort-Object Count -Descending | Select-Object -First ([Math]::Min(20, $MaxLines)) | ForEach-Object { Trim-Line ("{0,4} x {1}" -f $_.Count, $_.Name) } }
        "--- autoplay / router lines ---"; $lines | Where-Object { $_ -match '\[(autoplay|router)\]' } | Select-Object -Last $MaxLines | ForEach-Object { Trim-Line $_ }
        "--- last lines ---"; $lines | Select-Object -Last 8 | ForEach-Object { Trim-Line $_ }
    } else { "NO GAME LOG WRITTEN in $logDir (the game did not reach Log.Init)" }
    $eng = @()
    foreach ($f in $out, $err) { if (Test-Path $f) { $eng += Get-Content $f -Encoding UTF8 | Where-Object { $_ -match 'ERROR|SCRIPT ERROR|Exception|Unhandled|at PartyElephant' -and $_ -notmatch '^\s*[\d.]+ (INF|WRN|ERR|DBG) ' } } }
    if ($eng.Count) { "--- engine output: distinct problem lines ($($eng.Count) total) ---"; $eng | Group-Object | Sort-Object Count -Descending | Select-Object -First $MaxLines | ForEach-Object { Trim-Line ("{0,4} x {1}" -f $_.Count, $_.Name.Trim()) } }
}
finally { if ($held) { $mx.ReleaseMutex() }; $mx.Dispose() }
