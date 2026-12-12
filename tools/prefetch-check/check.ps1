# Checks the speech clip cache and the prefetch against a stub speech server (plan 4.9). One run, about 90 seconds:
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\prefetch-check\check.ps1 [-Lang zh-TW|en] [-Bots 8]
# What it does: builds and starts the Go stub (tools\prefetch-check\main.go, port 8799), starts the game in the lobby with the stub as the
# speech server and a clean data folder, and uses the game's test hooks (docs\ARCHITECTURE.md, section 5.1):
#   t=25 and 27: an unplanned line, twice  -> the first is a miss (one /speak call, then cached), the second a hit (no call)
#   t=35 and 37: another such pair
#   t=15:        a planned clip that is cached -> a hit
#   t=60:        the cache is emptied and the plan refills
# Then it prints the prefetch log lines and the stub's view: calls, maximum simultaneous requests, calls for the test lines (2 for 4 speaks),
# and what the stub saw around the live call (cancelled prefetch requests, quiet until about 1.5 s after the live line).
param([string]$Lang = 'zh-TW', [int]$Bots = 8)
$ErrorActionPreference = 'Continue'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$Root = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$go = 'C:\Program Files\Go\bin\go.exe'
$work = Join-Path $env:TEMP 'pe_prefetch_check'
Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory $work | Out-Null
$stubExe = Join-Path $work 'stub.exe'
Push-Location $PSScriptRoot; & $go build -o $stubExe . ; Pop-Location
if (-not (Test-Path $stubExe)) { 'stub build failed'; exit 1 }
Get-Process stub -ErrorAction SilentlyContinue | Stop-Process -Force
$log = Join-Path $work 'stub.log'
$p = Start-Process $stubExe -ArgumentList '-addr', '127.0.0.1:8799' -RedirectStandardOutput $log -WindowStyle Hidden -PassThru
Start-Sleep 1
try {
    $data = Join-Path $work 'data'
    $args1 = "--win --mute --dev --bots $Bots --lang=$Lang --data=$data --broadcast-url=http://127.0.0.1:8799 --prefetch-say-at=15 --prefetch-live-at=25,27,35,37 --prefetch-clear-at=60 --prefetch-log-at=10,20,59,59.9,75,90 --quit-at=92"
    & (Join-Path $Root 'tools\godot\run.ps1') -GameArgs $args1 -Timeout 200 -MaxLines 1 | Out-Host
    $gl = Get-ChildItem (Join-Path $data 'logs') -Filter 'game_*.log' | Sort-Object LastWriteTime | Select-Object -Last 1
    "--- game log: prefetch and test lines"
    Select-String -Path $gl.FullName -Pattern '\[prefetch\]|\[test\]' | ForEach-Object { $_.Line.Substring(0, [Math]::Min(200, $_.Line.Length)) }
} finally { Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue }
Start-Sleep 1
"--- stub"
$lines = Get-Content $log -Encoding UTF8
$posts = @($lines | Where-Object { $_ -match 'POST /speak' })
"calls: $($posts.Count)"
$max = ($posts | ForEach-Object { if ($_ -match 'max=(\d+)') { [int]$Matches[1] } } | Measure-Object -Maximum).Maximum
"maximum simultaneous requests seen: $max (2 prefetch + at most one live line for the few ms before the prefetch requests are cancelled)"
$test = @($posts | Where-Object { $_ -match 'PFTEST' })
"calls for the test lines: $($test.Count) (expected 2: four speaks, two of them cache hits)"
$cancelled = @($lines | Where-Object { $_ -match 'client cancelled' }).Count
"requests the client cancelled (prefetch yielding to live speech, and cut lines): $cancelled"
foreach ($t in $test) {
    $i = [array]::IndexOf($lines, $t)
    "--- around: " + $t.Substring(0, [Math]::Min(80, $t.Length))
    $lines[([Math]::Max(0, $i - 4))..([Math]::Min($lines.Count - 1, $i + 10))] | ForEach-Object { $_.Substring(0, [Math]::Min(130, $_.Length)) }
}
