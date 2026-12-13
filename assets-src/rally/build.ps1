# Build rally assets through the throttled Blender wrapper (never launches blender.exe directly).
#   powershell -NoProfile -ExecutionPolicy Bypass -File assets-src\rally\build.ps1 car_dasher.py prop_snowman.py
#   powershell -NoProfile -ExecutionPolicy Bypass -File assets-src\rally\build.ps1            (every car_*.py, prop_*.py, globe_*.py)
# Extra switches: -NoRender
[CmdletBinding(PositionalBinding=$false)]
param([switch]$NoRender, [string]$Previews = "", [string]$Views = "", [string]$Tint = "", [string]$Tints = "", [string]$Suffix = "", [string]$Res = "", [int]$Samples = 0, [switch]$Outline, [switch]$NoTextures, [Parameter(ValueFromRemainingArguments=$true)][string[]]$Scripts)
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
if (-not $Scripts -or $Scripts.Count -eq 0) {
    $Scripts = Get-ChildItem $PSScriptRoot -File | Where-Object { $_.Name -match '^(car|prop|globe|deco|wk)_.*\.py$' } | ForEach-Object { $_.Name }
}
$a = @('-b', '--factory-startup', '--python', (Join-Path $PSScriptRoot 'rally_pipeline.py'), '--')
if ($NoRender) { $a += '--no-render' }
if ($Previews) { $a += '--previews'; $a += $Previews }
if ($Views) { $a += '--views'; $a += $Views }
if ($Tints) { $a += "--tints"; $a += $Tints }
if ($Tint) { $a += '--tint'; $a += $Tint }
if ($Suffix) { $a += '--suffix'; $a += $Suffix }
if ($Res) { $a += '--res'; $a += $Res }
if ($Samples -gt 0) { $a += '--samples'; $a += "$Samples" }
if ($Outline) { $a += '--outline' }
if ($NoTextures) { $a += "--no-textures" }
foreach ($s in $Scripts) { if ([System.IO.Path]::IsPathRooted($s)) { $a += $s } else { $a += (Join-Path $PSScriptRoot $s) } }
& (Join-Path $root 'tools\run_blender.ps1') -A $a
exit $LASTEXITCODE
