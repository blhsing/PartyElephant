# Runs the Codex SDK driver with the portable Node under .local\tools (no system Node needed).
# .\run.ps1 driver.mjs --name trial1 --prompt "..."     |     .\run.ps1 steer.mjs trial1 "focus on X"
$node = Join-Path $PSScriptRoot "..\..\.local\tools\node-v26.15.0-win-x64\node.exe"
Set-Location $PSScriptRoot
& $node @args
