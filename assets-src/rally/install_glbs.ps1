# Installs the built GLBs into game\assets\minigames\rally\ with SHARED external textures (textures\lib\, one copy of each unique image).
#   powershell -NoProfile -ExecutionPolicy Bypass -File assets-src\rally\install_glbs.ps1 [-NewOnly]    (needs node on PATH or $env:NODE)
param([switch]$NewOnly)
$node = if ($env:NODE) { $env:NODE } else { 'node' }
$a = @((Join-Path $PSScriptRoot 'share_textures.mjs'))
if ($NewOnly) { $a += '--new-only' }
& $node @a
