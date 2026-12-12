# Contact sheets through the throttled Blender wrapper (Pillow lives in Blender's Python):
#   powershell -NoProfile -ExecutionPolicy Bypass -File assets-src\rally\sheets.ps1 [previewsDir] [outDir]
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$a = @('-b', '--factory-startup', '--python', (Join-Path $PSScriptRoot 'rally_sheet.py'), '--') + $args
& (Join-Path $root 'tools\run_blender.ps1') -A $a
exit $LASTEXITCODE
