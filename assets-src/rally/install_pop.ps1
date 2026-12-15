# Installs the Jingle Pop item, guard and talent models (assets-src\rally\_build\pop_*.glb, built by build.ps1 from pop_*.py) into
# game\assets\minigames\rally\ with shared external textures (textures\lib\, see share_textures.mjs), then writes the phones' 512 px copies of any
# new library image (textures\lib_512\) and refreshes textures\flat_colors.json (phone Low tier). Run tools\godot\import.ps1 afterwards (TV import).
#   powershell -NoProfile -ExecutionPolicy Bypass -File assets-src\rally\install_pop.ps1 [pop_robin pop_snowball ...]   (default: every pop_*.glb)
param([Parameter(ValueFromRemainingArguments = $true)][string[]]$Names)
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$node = if ($env:NODE) { $env:NODE } else { 'node' }
$py = 'C:\Program Files\Blender Foundation\Blender 5.2\5.2\python\bin\python.exe'
$tmp = Join-Path $env:TEMP 'pe_pop_glbs'
Remove-Item $tmp -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory $tmp | Out-Null
if ($Names -and $Names.Count -gt 0) { foreach ($n in $Names) { Copy-Item (Join-Path $PSScriptRoot "_build\$n.glb") $tmp } }
else { Copy-Item (Join-Path $PSScriptRoot '_build\pop_*.glb') $tmp }
& $node (Join-Path $PSScriptRoot 'share_textures.mjs') $tmp (Join-Path $root 'game\assets\minigames\rally')
& $py -I (Join-Path $PSScriptRoot 'textures\phone_lib_512.py')
& $py -I (Join-Path $root 'tools\phone_texture_means.py')
