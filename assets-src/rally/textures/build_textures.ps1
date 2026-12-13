# powershell -NoProfile -ExecutionPolicy Bypass -File assets-src\rally\textures\build_textures.ps1 <ambientCG download dir>
$root = Split-Path -Parent (Split-Path -Parent (Split-Path -Parent $PSScriptRoot))
$a = @('-b', '--factory-startup', '--python', (Join-Path $PSScriptRoot 'build_textures.py'), '--') + $args
& (Join-Path $root 'tools\run_blender.ps1') -A $a
exit $LASTEXITCODE
