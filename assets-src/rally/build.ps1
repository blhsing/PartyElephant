# Build rally assets through the throttled Blender wrapper (never launches blender.exe directly).
#   powershell -NoProfile -ExecutionPolicy Bypass -File assets-src\rally\build.ps1 car_dasher.py prop_snowman.py
#   powershell -NoProfile -ExecutionPolicy Bypass -File assets-src\rally\build.ps1            (every car_*.py, prop_*.py, globe_*.py)
# Extra switches: -NoRender
param([switch]$NoRender, [Parameter(ValueFromRemainingArguments=$true)][string[]]$Scripts)
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
if (-not $Scripts -or $Scripts.Count -eq 0) {
    $Scripts = Get-ChildItem $PSScriptRoot -File | Where-Object { $_.Name -match '^(car|prop|globe)_.*\.py$' } | ForEach-Object { $_.Name }
}
$a = @('-b', '--factory-startup', '--python', (Join-Path $PSScriptRoot 'rally_pipeline.py'), '--')
if ($NoRender) { $a += '--no-render' }
foreach ($s in $Scripts) { if ([System.IO.Path]::IsPathRooted($s)) { $a += $s } else { $a += (Join-Path $PSScriptRoot $s) } }
& (Join-Path $root 'tools\run_blender.ps1') -A $a
exit $LASTEXITCODE
