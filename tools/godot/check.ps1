# Compile-check the Godot game (game/PartyElephant.Game.csproj, which also compiles PartyElephant.Core) into a
# private temp folder, so several people can check at the same time without touching the shared build folders.
#   powershell -NoProfile -File tools\godot\check.ps1                          # totals per file + first errors
#   powershell -NoProfile -File tools\godot\check.ps1 -Files Screens\Lobby.cs  # only errors in these files (paths below game\src)
#   powershell -NoProfile -File tools\godot\check.ps1 -Warnings -Max 80
param([string[]]$Files = @(), [int]$Max = 40, [switch]$Warnings)
$ErrorActionPreference = 'Continue'
$Root = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$Game = Join-Path $Root 'game'
$Proj = Join-Path $Game 'PartyElephant.Game.csproj'
if ($Files.Count -eq 1 -and $Files[0] -match ',') { $Files = $Files[0].Split(',') }
$tmp = Join-Path $env:TEMP ("pe_godot_chk_" + [Guid]::NewGuid().ToString('N').Substring(0, 8))
New-Item -ItemType Directory -Force $tmp | Out-Null
try {
    # Only the game project gets private obj/bin folders; the referenced Core project builds in its usual place.
    $out = dotnet build $Proj -c Debug -nologo -v q -nodeReuse:false "-p:IntermediateOutputPath=$tmp\obj\" "-p:OutputPath=$tmp\bin\" "-p:GenerateFullPaths=true" 2>&1 | ForEach-Object { "$_" }
    $pat = if ($Warnings) { ': (error|warning) ' } else { ': error ' }
    $esc = [regex]::Escape("$Game\src\")
    $errs = $out | Where-Object { $_ -match $pat } | ForEach-Object { ($_ -replace '\s*\[[^\]]+\.csproj[^\]]*\]\s*$', '') -replace "^$esc", '' -replace ('^' + [regex]::Escape("$Root\")), '' } | Sort-Object -Unique
    if ($Files.Count -gt 0) {
        $mine = $errs | Where-Object { $l = $_; ($Files | Where-Object { $l.StartsWith($_ + '(') }).Count -gt 0 }
        "TOTAL errors in project: $($errs.Count); in [$($Files -join ', ')]: $($mine.Count)"
        $mine | Select-Object -First $Max
        if ($mine.Count -gt $Max) { "... $($mine.Count - $Max) more" }
    }
    else {
        "TOTAL: $($errs.Count)"
        $errs | ForEach-Object { ($_ -split '\(')[0] } | Group-Object | Sort-Object Count -Descending | ForEach-Object { "{0,5}  {1}" -f $_.Count, $_.Name }
        "--- first $Max ---"
        $errs | Select-Object -First $Max
    }
    if ($errs.Count -eq 0 -or ($Warnings -and -not ($errs | Where-Object { $_ -match ': error ' }))) {
        if ($out | Where-Object { $_ -match 'Build succeeded|0 Error' }) { "BUILD OK" } elseif ($errs.Count -eq 0) { "NO ERRORS PARSED - raw tail:"; $out | Select-Object -Last 15 }
    }
}
finally { Remove-Item $tmp -Recurse -Force -ErrorAction SilentlyContinue }
