# Composite hero renders through the throttled wrapper:
#   powershell -NoProfile -ExecutionPolicy Bypass -File assets-src\rally\scene.ps1 santa|pack|roadside out.png [1600x900] [samples]
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$a = @('-b', '--factory-startup', '--python', (Join-Path $PSScriptRoot 'rally_scene.py'), '--') + $args
& (Join-Path $root 'tools\run_blender.ps1') -A $a
exit $LASTEXITCODE
