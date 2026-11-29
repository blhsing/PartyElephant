# Build avatars through the throttled Blender wrapper. Options are handed to build_chibi.py (see its header):
#   powershell -NoProfile -ExecutionPolicy Bypass -File assets-src\characters\build.ps1 ids=f-cute-01,m-cool-01 no-glb
#   powershell -NoProfile -ExecutionPolicy Bypass -File assets-src\characters\build.ps1            (all 72)
# Write options WITHOUT the leading dashes (PowerShell swallows "--x"); "ids=a,b" becomes "--ids a,b".
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$a = @('-b', '--factory-startup', '--python', (Join-Path $PSScriptRoot 'build_chibi.py'), '--')
foreach ($o in $args) { $kv = "$o" -split '=', 2; $a += ('--' + $kv[0]); if ($kv.Count -gt 1) { $a += $kv[1] } }
& (Join-Path $root 'tools\run_blender.ps1') -A $a
exit $LASTEXITCODE
