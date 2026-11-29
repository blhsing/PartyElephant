# Host screens: checks that every i18n key used in game/src/Screens and game/src/Ui exists in both
# game/i18n/zh-TW.json and game/i18n/en.json, and that both files have the same keys.
#   powershell -NoProfile -ExecutionPolicy Bypass -File assets-src\ui\check_i18n.ps1
$Root = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
function Flatten($obj, $prefix, $map) {
    foreach ($p in $obj.PSObject.Properties) {
        $k = if ($prefix) { "$prefix.$($p.Name)" } else { $p.Name }
        if ($p.Value -is [System.Management.Automation.PSCustomObject]) { Flatten $p.Value $k $map } else { $map[$k] = [string]$p.Value }
    }
}
$maps = @{}
foreach ($lang in 'zh-TW', 'en') {
    $m = @{}
    Flatten (Get-Content (Join-Path $Root "game\i18n\$lang.json") -Raw -Encoding UTF8 | ConvertFrom-Json) '' $m
    $maps[$lang] = $m
    "$lang`: $($m.Count) keys"
}
$onlyZh = $maps['zh-TW'].Keys | Where-Object { -not $maps['en'].ContainsKey($_) }
$onlyEn = $maps['en'].Keys | Where-Object { -not $maps['zh-TW'].ContainsKey($_) }
if ($onlyZh) { "only in zh-TW: $($onlyZh -join ', ')" }
if ($onlyEn) { "only in en: $($onlyEn -join ', ')" }
$used = @{}
Get-ChildItem (Join-Path $Root 'game\src\Screens'), (Join-Path $Root 'game\src\Ui') -Filter *.cs | ForEach-Object {
    $text = Get-Content $_.FullName -Raw -Encoding UTF8
    foreach ($m in [regex]::Matches($text, '\bT\(\s*"([A-Za-z0-9_.]+)"')) { $used[$m.Groups[1].Value] = $_.Name }
    foreach ($m in [regex]::Matches($text, '"((?:lobby|menu|settings|net|pause|practice|we|results|podium|finished|saves|history|toast|hud|common|countdown|phase|connecting|serverError)\.[A-Za-z0-9_.]+)"')) { $used[$m.Groups[1].Value] = $_.Name }
}
$missing = $used.Keys | Where-Object { -not $_.EndsWith('.') -and -not $maps['zh-TW'].ContainsKey($_) } | Sort-Object
"used keys: $($used.Count); missing: $(@($missing).Count)"
foreach ($k in $missing) { "  MISSING $k  ($($used[$k]))" }
