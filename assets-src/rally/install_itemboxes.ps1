# Installs the Jingle Rally item boxes (assets-src\rally\_build\rally_itembox_*.glb, built by build.ps1 from rally_itembox_*.py) into
# game\assets\minigames\rally\ with shared external textures (textures\lib\, see share_textures.mjs), then writes the phones' 512 px copies of any
# new library image (textures\lib_512\) and refreshes textures\flat_colors.json (phone Low tier). Run tools\godot\import.ps1 afterwards (TV import).
#   powershell -NoProfile -ExecutionPolicy Bypass -File assets-src\rally\install_itemboxes.ps1     (needs node on PATH or $env:NODE)
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$node = if ($env:NODE) { $env:NODE } else { 'node' }
$py = 'C:\Program Files\Blender Foundation\Blender 5.2\5.2\python\bin\python.exe'
$tmp = Join-Path $env:TEMP 'pe_itembox_glbs'
Remove-Item $tmp -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory $tmp | Out-Null
Copy-Item (Join-Path $PSScriptRoot '_build\rally_itembox_*.glb') $tmp
& $node (Join-Path $PSScriptRoot 'share_textures.mjs') $tmp (Join-Path $root 'game\assets\minigames\rally')
& $py -I (Join-Path $PSScriptRoot 'textures\phone_lib_512.py')
& $py -I (Join-Path $root 'tools\phone_texture_means.py')
