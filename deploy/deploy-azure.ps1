# Party Elephant: phone page + signaling/relay (src/PartyElephant.Cloud) on the Azure App Service test-officialWebSite
# as virtual application /PartyElephant (physical path site\partyelephant-app), the same way MusicGenerator is deployed.
#
# SAFETY: this App Service is production for the DeskFerry relay (site root, /relay) and MusicGenerator and others.
#   - Files go only into site\partyelephant-app (Kudu VFS/zip API). The root app and other folders are never touched.
#   - The site is never restarted. Only this app's own process is stopped (by name) while its files are replaced.
#   - Site config: only virtualApplications is changed, and only by appending /PartyElephant when it is missing
#     (read first, all existing entries sent back unchanged), plus, only with -SiteSettings, WebSockets and Always On switched
#     from off to on. No site-wide app settings are written: this app's own
#     settings go into site\partyelephant-app\appsettings.Local.json.
#   - Afterwards /relay/health, /MusicGenerator/ and /MeetingPal/health are checked.
#
# Azure access: Get-AzureToken.ps1 (local Azure CLI, or the CLI signed in on the room b PC via .local\roomb.ps1).
#
#   powershell -NoProfile -ExecutionPolicy Bypass -File deploy\deploy-azure.ps1              # full deploy
#   powershell -NoProfile -ExecutionPolicy Bypass -File deploy\deploy-azure.ps1 -StaticOnly  # web/play only, no restart
# Only files that differ from the deployed ones are uploaded (their SHA-256 is read on the site first, in this app's own folder only), so the
# game is off for seconds, also over a slow line; -AllFiles uploads everything (about 160 MB).
#   ... -HostKey <key>   writes Cloud:HostKey (laptops must then send it: Transport:HostKey / PE_HOST_KEY)
#
# Party Elephant Online (src\PartyElephant.Cloud\Tunnel): a full deploy writes Tunnel:Key into appsettings.Local.json, read
# from the credential inventory row "PartyElephant prod internet tunnel key" on room b (D:\source\credentials\README.md,
# through .local\roomb.ps1). The key stays in memory and in that file only; it is never printed, and the local copies in
# publish\ are deleted after the upload. The other settings already in the deployed appsettings.Local.json (Cloud:HostKey)
# are kept. -SkipTunnelKey deploys without touching the tunnel key.
#
# Party Elephant Online hosted in this app (docs/AZURE_GAME_SERVER_PLAN.md, src\PartyElephant.Cloud\CloudApp.cs):
#   ... -OnlineMode local|tunnel   writes Online:Mode into appsettings.Local.json (local: this app runs the game; tunnel: forwards
#                                  to aiservices, the default). With -ModeOnly nothing is published: only that setting changes and
#                                  web.config is written back unchanged, which makes IIS restart this app's process (no kill).
#   ... -OnlineSecrets             writes Cookie:Key and Host:Key from the inventory rows "PartyElephant online cookie key" and
#                                  "PartyElephant online host key" on room b (the ones aiservices' secrets.json is built from).
#   ... -OnlineSecretsFile <json>  takes Cookie:Key, Host:Key and Writer:* from a secrets.json-shaped file (e.g. a copy of
#                                  aiservices' C:\ProgramData\AIServices\PartyElephantOnline\secrets.json, so sign-in cookies and the
#                                  laptops' host key stay valid) into appsettings.Local.json. Directory:Key, Tts:Key and Internet:Key
#                                  are ignored: the intranet bridge's aiservices end adds those. Values are never printed.
#   ... -EnableBridge              writes Bridge:Enabled=true (the intranet bridge on the tunnel key).
#   ... -SiteSettings              turns on WebSockets and Always On for the site if they are off (read first; only those two
#                                  properties are sent). Without it they are only reported.
param(
    [string]$ResourceGroup = "OfficialWebsite",
    [string]$Site = "test-officialWebSite",
    [string]$Subscription = $env:PE_AZURE_SUBSCRIPTION,   # or .local\azure.json {"subscription": "<id>"}
    [string]$Scm = "https://test-officialwebsite.scm.azurewebsites.net",
    [string]$PublicUrl = "https://test-officialwebsite.azurewebsites.net",
    [switch]$StaticOnly,
    [switch]$AllFiles,           # upload every file, not only those whose content differs from the deployed ones
    [string]$HostKey,
    [string]$TunnelKeyRow = "PartyElephant prod internet tunnel key",
    [string]$CredentialsPath = 'D:\source\credentials\README.md',   # on room b
    [string]$RoomB = (Join-Path $PSScriptRoot "..\.local\roomb.ps1"),
    [switch]$SkipTunnelKey,
    [switch]$SkipVerify,
    [ValidateSet("", "local", "tunnel")][string]$OnlineMode = "",
    [switch]$ModeOnly,
    [switch]$OnlineSecrets,
    [switch]$EnableBridge,
    [string]$OnlineSecretsFile,
    [switch]$SiteSettings
)
$ErrorActionPreference = "Stop"
$repo = (Resolve-Path "$PSScriptRoot\..").Path
if (-not $Subscription) {
    $localCfg = Join-Path $repo ".local\azure.json"
    if (Test-Path -LiteralPath $localCfg) { $Subscription = (Get-Content -Raw -LiteralPath $localCfg | ConvertFrom-Json).subscription }
}
if (-not $Subscription) { throw "Azure subscription id missing: pass -Subscription, set PE_AZURE_SUBSCRIPTION, or create .local\azure.json" }
$folder = "partyelephant-app"
$virtualPath = "/PartyElephant"
$processName = "PartyElephant.Cloud"
Add-Type -AssemblyName System.IO.Compression.FileSystem

function New-Zip([string]$from, [string]$zip) {
    if (Test-Path -LiteralPath $zip) { Remove-Item -LiteralPath $zip -Force }
    # .NET's ZipFile writes '/' separators (PowerShell 5.1 Compress-Archive writes '\').
    [IO.Compression.ZipFile]::CreateFromDirectory($from, $zip, [IO.Compression.CompressionLevel]::Optimal, $false)
}

function Test-Url([string]$url) {
    try { return (Invoke-WebRequest -UseBasicParsing $url -TimeoutSec 60 -Headers @{ "Cache-Control" = "no-cache" }).StatusCode }
    catch { if ($_.Exception.Response) { return [int]$_.Exception.Response.StatusCode } return "error: $($_.Exception.Message)" }
}

function Assert-Neighbours([string]$when) {
    $relay = Test-Url "$PublicUrl/relay/health"
    $mg = Test-Url "$PublicUrl/MusicGenerator/"
    $mp = Test-Url "$PublicUrl/MeetingPal/health"   # API-only app: its root path is a 404 by design
    Write-Host "  $when /relay/health -> $relay, /MusicGenerator/ -> $mg, /MeetingPal/health -> $mp"
    return ($relay -eq 200 -and $mg -eq 200 -and $mp -eq 200)
}

# A key from an inventory row on room b (cell 6, as AIServicesPortal deploy\internet-front reads it). Returned in memory only.
function Get-InventoryKey([string]$rowName) {
    if (-not (Test-Path -LiteralPath $RoomB)) { throw "No room b helper at $RoomB (needed for '$rowName')" }
    $remote = @"
`$row = [IO.File]::ReadAllLines('$CredentialsPath', [Text.Encoding]::UTF8) | Where-Object { `$_.StartsWith('| $rowName |') } | Select-Object -First 1
if (-not `$row) { 'NOROW' } else { 'KEY:' + `$row.Split('|')[6].Trim() }
"@
    $out = @(& $RoomB -Command $remote)
    if ($out -contains 'NOROW') { throw "No '$rowName' row in $CredentialsPath on room b" }
    $line = $out | Where-Object { "$_" -like "KEY:*" } | Select-Object -First 1
    if (-not $line -or "$line".Length -lt 20) { throw "Could not read the key from room b (row '$rowName')" }
    return "$line".Substring(4)
}

function Get-TunnelKey { return Get-InventoryKey $TunnelKeyRow }

# Sets $obj.$section.$name, keeping whatever else the section holds.
function Set-Setting($obj, [string]$section, [string]$name, [string]$value) {
    if (-not $obj.Contains($section) -or $null -eq $obj[$section]) { $obj[$section] = [ordered]@{} }
    $s = $obj[$section]
    if ($s -is [System.Management.Automation.PSCustomObject]) {
        $h = [ordered]@{}; foreach ($p in $s.PSObject.Properties) { $h[$p.Name] = $p.Value }; $s = $h; $obj[$section] = $s
    }
    $s[$name] = $value
}

# The deployed appsettings.Local.json as an ordered table (empty when there is none yet); its values are never printed.
function Get-DeployedSettings {
    $settings = [ordered]@{}
    try {
        $deployed = Invoke-RestMethod -Uri "$Scm/api/vfs/site/$folder/appsettings.Local.json" -Headers $auth
        if ($deployed -is [string]) { $deployed = $deployed | ConvertFrom-Json }
        foreach ($p in $deployed.PSObject.Properties) { $settings[$p.Name] = $p.Value }
        Write-Host "  keeping the deployed appsettings.Local.json sections: $(@($settings.Keys) -join ', ')"
    }
    catch { Write-Host "  no deployed appsettings.Local.json yet" }
    return $settings
}

# Online:Mode and the game's secrets (Cookie:Key, Host:Key, Writer:*) from -OnlineSecretsFile; only the names are printed.
function Add-OnlineSettings($settings) {
    if ($OnlineMode) { Set-Setting $settings "Online" "Mode" $OnlineMode; Write-Host "  Online:Mode = $OnlineMode" }
    # the intranet bridge (src\PartyElephant.Cloud\Bridge) on the tunnel key; a separate Bridge:Key would take precedence
    if ($EnableBridge) { Set-Setting $settings "Bridge" "Enabled" "true"; Write-Host "  Bridge:Enabled = true" }
    if ($OnlineSecrets) {
        # the same rows deploy\online\Install-Online.ps1 puts into aiservices' secrets.json: sign-in cookies and the laptops' host key stay valid
        Write-Host "== online keys (inventory rows on room b; not printed) =="
        Set-Setting $settings "Cookie" "Key" (Get-InventoryKey 'PartyElephant online cookie key')
        Set-Setting $settings "Host" "Key" (Get-InventoryKey 'PartyElephant online host key')
        Write-Host "  Cookie:Key, Host:Key set"
    }
    if ($OnlineSecretsFile) {
        if (-not (Test-Path -LiteralPath $OnlineSecretsFile)) { throw "-OnlineSecretsFile $OnlineSecretsFile not found" }
        $src = Get-Content -Raw -LiteralPath $OnlineSecretsFile | ConvertFrom-Json
        $taken = @()
        foreach ($pair in @(@("Cookie", "Key"), @("Host", "Key"))) {
            $sec = $src.($pair[0])
            if ($sec -and $sec.($pair[1])) { Set-Setting $settings $pair[0] $pair[1] ([string]$sec.($pair[1])); $taken += "$($pair[0]):$($pair[1])" }
        }
        if ($src.Writer) { foreach ($p in $src.Writer.PSObject.Properties) { Set-Setting $settings "Writer" $p.Name ([string]$p.Value); $taken += "Writer:$($p.Name)" } }
        Write-Host "  from the secrets file: $(if ($taken) { $taken -join ', ' } else { 'nothing' }) (Directory, Tts and Internet keys are left to the bridge)"
        if ($taken -notcontains "Cookie:Key") { Write-Warning "no Cookie:Key in $OnlineSecretsFile : sign-ins would not survive a restart" }
    }
}

function Save-SettingsFile($settings, [string]$path) {
    [IO.File]::WriteAllText($path, ($settings | ConvertTo-Json -Depth 6), (New-Object Text.UTF8Encoding($false)))
}

# Waits until /api/health reports the wanted online mode (the app restarts with the new appsettings.Local.json).
function Wait-OnlineMode([string]$mode) {
    for ($i = 0; $i -lt 24; $i++) {
        Start-Sleep 5
        try { $h = Invoke-RestMethod -Uri "$PublicUrl$virtualPath/api/health" -TimeoutSec 60; if ($h.online -eq $mode) { return $true } } catch { }
    }
    return $false
}

# Removes from $dir (a staging folder) every file the site already has with the same content under site\$remoteDir. Reads only; throws when the
# site's list cannot be read (before anything is stopped). web.config always stays: a full deploy swaps it to stop the app.
function Remove-Unchanged([string]$dir, [string]$remoteDir) {
    if ($AllFiles) { return }
    Write-Host "== compare with the deployed files =="
    $script = '$ProgressPreference="SilentlyContinue"; $r=(Get-Location).Path.TrimEnd("\")+"\"; Get-ChildItem -Recurse -File | ForEach-Object { $h=(Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256 -ErrorAction SilentlyContinue).Hash; if ($h) { [Console]::Out.WriteLine($h+" "+$_.FullName.Substring($r.Length)) } }'
    $enc = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($script))
    $body = @{ command = "powershell -NoProfile -NonInteractive -EncodedCommand $enc"; dir = "site\$remoteDir" } | ConvertTo-Json
    $r = Invoke-RestMethod -Method Post -Uri "$Scm/api/command" -Headers $auth -Body $body -ContentType "application/json" -TimeoutSec 300
    $have = @{}
    foreach ($line in ("$($r.Output)" -split "\r?\n")) { if ($line -match '^([0-9A-F]{64}) (.+)$') { $have[$Matches[2].ToLowerInvariant()] = $Matches[1] } }
    if ($have.Count -lt 50) { throw "could not read the deployed files' hashes (got $($have.Count)); nothing was changed. -AllFiles uploads everything" }
    $base = (Resolve-Path -LiteralPath $dir).Path.TrimEnd("\") + "\"; $kept = 0; $same = 0
    foreach ($f in @(Get-ChildItem -LiteralPath $dir -Recurse -File)) {
        $rel = $f.FullName.Substring($base.Length)
        if ($rel -ne "web.config" -and $have[$rel.ToLowerInvariant()] -eq (Get-FileHash -LiteralPath $f.FullName -Algorithm SHA256).Hash) { Remove-Item -LiteralPath $f.FullName -Force; $same++ }
        else { $kept++ }
    }
    Write-Host "  $kept files differ or are new, $same are already there"
}

Write-Host "== check neighbours before =="
if (-not (Assert-Neighbours "before:")) { Write-Warning "a neighbour app is already unhealthy before this deploy" }

Write-Host "== Azure token =="
$token = & "$PSScriptRoot\Get-AzureToken.ps1"
$auth = @{ Authorization = "Bearer $token" }

$publish = Join-Path $repo "publish\partyelephant-azure"
if ($ModeOnly) {
    # cutover / rollback: one setting, no publish, no kill
    if (-not $OnlineMode -and -not $OnlineSecrets -and -not $OnlineSecretsFile -and -not $EnableBridge) { throw "-ModeOnly needs -OnlineMode (and/or -OnlineSecrets, -OnlineSecretsFile)" }
    Write-Host "== appsettings.Local.json: Online settings only =="
    $settings = Get-DeployedSettings
    Add-OnlineSettings $settings
    $tmp = Join-Path ([IO.Path]::GetTempPath()) ("pe-local-" + [guid]::NewGuid().ToString("N") + ".json")
    try {
        Save-SettingsFile $settings $tmp
        Invoke-RestMethod -Method Put -Uri "$Scm/api/vfs/site/$folder/appsettings.Local.json" -Headers ($auth + @{ "If-Match" = "*" }) -InFile $tmp -ContentType "application/json" | Out-Null
    }
    finally { if (Test-Path -LiteralPath $tmp) { Remove-Item -LiteralPath $tmp -Force } }
    Write-Host "== restart this app (web.config written back unchanged) =="
    $wc = Invoke-WebRequest -UseBasicParsing -Uri "$Scm/api/vfs/site/$folder/web.config" -Headers $auth
    Invoke-RestMethod -Method Put -Uri "$Scm/api/vfs/site/$folder/web.config" -Headers ($auth + @{ "If-Match" = "*" }) -Body $wc.Content -ContentType "application/xml" | Out-Null
    if ($OnlineMode) {
        if (Wait-OnlineMode $OnlineMode) { Write-Host "  $virtualPath/api/health reports online = $OnlineMode" }
        else { throw "$virtualPath/api/health does not report online = $OnlineMode after 2 minutes: check %HOME%\LogFiles\partyelephant*" }
    }
    if (-not (Assert-Neighbours "after:")) { throw "a neighbour app does not answer after the change: check now" }
    return
}
if ($StaticOnly) {
    Write-Host "== stage web/play =="
    $stage = Join-Path $repo "publish\partyelephant-static"
    if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force }
    Copy-Item -LiteralPath (Join-Path $repo "web\play") -Destination $stage -Recurse
    Get-ChildItem -LiteralPath $stage -Recurse -Filter *.md | ForEach-Object { Remove-Item -LiteralPath $_.FullName -Force }
    # designer-only tooling and review screenshots never go online
    foreach ($d in "_tools", "_review", ".gitignore") { $p = Join-Path $stage $d; if (Test-Path -LiteralPath $p) { Remove-Item -LiteralPath $p -Recurse -Force } }
    # the phone views' full models (same list as src\PartyElephant.Cloud\PartyElephant.Cloud.csproj and web/play/js/models3d.js)
    $src = Join-Path $repo "game\assets\minigames\rally"; $dst = Join-Path $stage "models\rally"
    New-Item -ItemType Directory -Force -Path (Join-Path $dst "textures\lib"), (Join-Path $dst "textures\lib_512") | Out-Null
    foreach ($pat in "car_*.glb", "sky_santa_sleigh.glb", "wk_gift_box_*.glb", "rally_itembox_*.glb", "prop_locomotive.glb", "prop_gift_chute.glb") {
        Get-ChildItem -LiteralPath $src -Filter $pat | Where-Object { $_.Name -notlike "*_lod.glb" } | Copy-Item -Destination $dst
    }
    Copy-Item -LiteralPath (Join-Path $src "sky_santa_sleigh_lod.glb") -Destination $dst
    # the Low graphics level (and far karts): the cars' far LODs and the library textures' mean colours
    Get-ChildItem -LiteralPath $src -Filter "car_*_lod.glb" | Copy-Item -Destination $dst
    Copy-Item -LiteralPath (Join-Path $src "textures\flat_colors.json") -Destination (Join-Path $dst "textures")
    # the textured scenery of the Rally view on Standard and High (web/play/js/rallyscenery.js): ground texture arrays, the roadside prop pack and its atlas
    New-Item -ItemType Directory -Force -Path (Join-Path $dst "phone") | Out-Null
    Get-ChildItem -LiteralPath (Join-Path $src "phone") -File | Where-Object { $_.Extension -in ".glb", ".json", ".jpg", ".webp" } | Copy-Item -Destination (Join-Path $dst "phone")
    # online play's Bumper Bash view (web/play/js/bumper3d.js): the Pop phone kit's shore props and the Bumper props pack; Trapdoor Twirl's stage (trapdoor3d.js)
    foreach ($kit in "pop\phone", "bumper\phone", "trapdoor\phone") {
        $ks = Join-Path $repo "game\assets\minigames\$kit"; $kd = Join-Path $stage "models\$kit"
        if (-not (Test-Path -LiteralPath $ks)) { continue }
        New-Item -ItemType Directory -Force -Path $kd | Out-Null
        Get-ChildItem -LiteralPath $ks -File | Where-Object { $_.Extension -in ".glb", ".json", ".webp" } | Copy-Item -Destination $kd
    }
    # the players' avatars in the phone's karts (models3d.js AVATAR_DIR) and their decimated, pre-posed low variants (AVATAR_LOD_DIR)
    $cdst = Join-Path $stage "models\characters"; New-Item -ItemType Directory -Force -Path (Join-Path $cdst "lod") | Out-Null
    Get-ChildItem -LiteralPath (Join-Path $repo "game\assets\characters") -Filter "?-*-??.glb" | Copy-Item -Destination $cdst
    Get-ChildItem -LiteralPath (Join-Path $repo "game\assets\characters\lod") -Filter "?-*-??.glb" | Copy-Item -Destination (Join-Path $cdst "lod")
    New-Item -ItemType Directory -Force -Path (Join-Path $cdst "lod_glide") | Out-Null
    Get-ChildItem -LiteralPath (Join-Path $repo "game\assets\characters\lod_glide") -Filter "?-*-??.glb" | Copy-Item -Destination (Join-Path $cdst "lod_glide")   # Glide (online): the riders lying on their planes
    foreach ($t in "lib", "lib_512") { Get-ChildItem -LiteralPath (Join-Path $src "textures\$t") -File | Where-Object { $_.Extension -in ".jpg", ".png" } | Copy-Item -Destination (Join-Path $dst "textures\$t") }
    # online mode's music, crowd and effects (web/play/js/online/gameaudio.js): web\online-audio -> play\audio\online
    $adst = Join-Path $stage "audio\online"; New-Item -ItemType Directory -Force -Path $adst | Out-Null
    Get-ChildItem -LiteralPath (Join-Path $repo "web\online-audio") -File | Where-Object { $_.Extension -in ".m4a", ".json" } | Copy-Item -Destination $adst
    Remove-Unchanged $stage "$folder\play"
    $zip = Join-Path $repo "publish\partyelephant-static.zip"
    New-Zip $stage $zip
    Write-Host "== upload play/ (app keeps running) =="
    Invoke-RestMethod -Method Put -Uri "$Scm/api/zip/site/$folder/play/" -Headers $auth -InFile $zip -ContentType "application/zip" -TimeoutSec 600 | Out-Null
}
else {
    Write-Host "== publish =="
    if (Test-Path -LiteralPath $publish) { Remove-Item -LiteralPath $publish -Recurse -Force }
    & dotnet publish (Join-Path $repo "src\PartyElephant.Cloud\PartyElephant.Cloud.csproj") -c Release -r win-x64 --self-contained false -o $publish --nologo | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "publish failed" }
    if (-not (Test-Path (Join-Path $publish "web.config"))) { throw "web.config missing from the publish output" }
    if (-not (Test-Path (Join-Path $publish "PartyElephant.Cloud.exe"))) { throw "PartyElephant.Cloud.exe missing from the publish output" }
    Get-ChildItem -LiteralPath $publish -Recurse -Filter *.pdb | ForEach-Object { Remove-Item -LiteralPath $_.FullName -Force }
    $localSettings = Join-Path $publish "appsettings.Local.json"
    if ($HostKey -or -not $SkipTunnelKey -or $OnlineMode -or $OnlineSecrets -or $OnlineSecretsFile -or $EnableBridge) {
        # start from the deployed file so a setting this run does not write (Cloud:HostKey, Online:Mode, Cookie:Key ...) survives;
        # its values are never printed
        $settings = Get-DeployedSettings
        if ($HostKey) { Set-Setting $settings "Cloud" "HostKey" $HostKey }
        if (-not $SkipTunnelKey) {
            Write-Host "== tunnel key (inventory row '$TunnelKeyRow' on room b; not printed) =="
            Set-Setting $settings "Tunnel" "Key" (Get-TunnelKey)
        }
        Add-OnlineSettings $settings
        Save-SettingsFile $settings $localSettings
    }
    else {
        # a deploy that writes no setting must not drop the deployed file: the zip extract leaves files it does not carry alone
        Write-Host "  appsettings.Local.json: the deployed file stays as it is"
    }
    Remove-Unchanged $publish $folder
    $zip = Join-Path $repo "publish\partyelephant-azure.zip"
    New-Zip $publish $zip
    Write-Host ("zip: {0:N1} MB" -f ((Get-Item $zip).Length / 1MB))
    if (-not $AllFiles -and (Get-Item $zip).Length -gt 25MB) { throw "more than 25 MB changed: the game would be off for the whole upload. Nothing was changed; run -StaticOnly first (the game keeps running), or -AllFiles" }

    Write-Host "== stop this app only =="
    # httpPlatformHandler ignores app_offline.htm: swap in a handler-less web.config (IIS stops the child process),
    # stop any straggler of THIS app by process name through Kudu, then extract; the zip's web.config brings it back.
    $exists = $true
    try { Invoke-RestMethod -Uri "$Scm/api/vfs/site/$folder/" -Headers $auth | Out-Null } catch { $exists = $false }
    if ($exists) {
        $offline = '<?xml version="1.0" encoding="utf-8"?><configuration><location path="." inheritInChildApplications="false"><system.webServer><handlers><remove name="aspNetCore" /></handlers></system.webServer></location></configuration>'
        Invoke-RestMethod -Method Put -Uri "$Scm/api/vfs/site/$folder/web.config" -Headers ($auth + @{ "If-Match" = "*" }) -Body $offline -ContentType "application/xml" | Out-Null
        Start-Sleep 5
        foreach ($p in (Invoke-RestMethod -Uri "$Scm/api/processes" -Headers $auth)) {
            if ($p.name -eq $processName) {
                Write-Host "  stopping $processName (pid $($p.id))"
                # it often exits by itself between the listing and this call (IIS stops it for the swapped web.config): gone is what we want
                try { Invoke-RestMethod -Method Delete -Uri "$Scm/api/processes/$($p.id)" -Headers $auth | Out-Null }
                catch { if ("$($_.ErrorDetails.Message) $($_.Exception.Message)" -notmatch 'is not running|404') { throw } }
            }
        }
        Start-Sleep 2
    }
    else {
        Write-Host "  first deploy: creating site\$folder"
        Invoke-RestMethod -Method Put -Uri "$Scm/api/vfs/site/$folder/" -Headers $auth | Out-Null
    }

    Write-Host "== upload =="
    # the keys are in the publish folder and the zip only until the upload is done
    try { Invoke-RestMethod -Method Put -Uri "$Scm/api/zip/site/$folder/" -Headers $auth -InFile $zip -ContentType "application/zip" -TimeoutSec 600 | Out-Null }
    finally { foreach ($f in $localSettings, $zip) { if (Test-Path -LiteralPath $f) { Remove-Item -LiteralPath $f -Force } } }

    Write-Host "== virtual application $virtualPath =="
    $configUrl = "https://management.azure.com/subscriptions/$Subscription/resourceGroups/$ResourceGroup/providers/Microsoft.Web/sites/$Site/config/web?api-version=2023-12-01"
    $config = Invoke-RestMethod -Uri $configUrl -Headers $auth
    $apps = @($config.properties.virtualApplications)
    if ($apps | Where-Object { $_.virtualPath -eq $virtualPath }) {
        Write-Host "  already present"
    }
    else {
        $before = ($apps | ForEach-Object { "$($_.virtualPath)=$($_.physicalPath)" }) -join ", "
        Write-Host "  current: $before"
        $apps += [pscustomobject]@{ virtualPath = $virtualPath; physicalPath = "site\$folder"; preloadEnabled = $true; virtualDirectories = $null }
        $body = @{ properties = @{ virtualApplications = $apps } } | ConvertTo-Json -Depth 6
        Invoke-RestMethod -Method Patch -Uri $configUrl -Headers $auth -Body $body -ContentType "application/json" | Out-Null
        $after = @((Invoke-RestMethod -Uri $configUrl -Headers $auth).properties.virtualApplications)
        Write-Host "  now: $(($after | ForEach-Object { "$($_.virtualPath)=$($_.physicalPath)" }) -join ', ')"
        foreach ($a in $apps) {
            if (-not ($after | Where-Object { $_.virtualPath -eq $a.virtualPath -and $_.physicalPath -eq $a.physicalPath })) { throw "virtual application $($a.virtualPath) changed unexpectedly" }
        }
    }

    # Party Elephant Online in this app needs WebSockets (/online/ws) and Always On (the 60 Hz loop must not be unloaded when idle).
    # Both are site-wide: reported always, changed only with -SiteSettings, and then only from off to on.
    Write-Host "== site settings (WebSockets, Always On) =="
    $web = (Invoke-RestMethod -Uri $configUrl -Headers $auth).properties
    Write-Host "  webSocketsEnabled = $($web.webSocketsEnabled), alwaysOn = $($web.alwaysOn), numberOfWorkers = $($web.numberOfWorkers), use32BitWorkerProcess = $($web.use32BitWorkerProcess)"
    $patch = @{}
    if (-not $web.webSocketsEnabled) { $patch.webSocketsEnabled = $true }
    if (-not $web.alwaysOn) { $patch.alwaysOn = $true }
    if ($patch.Count -gt 0) {
        if ($SiteSettings) {
            Invoke-RestMethod -Method Patch -Uri $configUrl -Headers $auth -Body (@{ properties = $patch } | ConvertTo-Json -Depth 3) -ContentType "application/json" | Out-Null
            $now = (Invoke-RestMethod -Uri $configUrl -Headers $auth).properties
            Write-Host "  now: webSocketsEnabled = $($now.webSocketsEnabled), alwaysOn = $($now.alwaysOn)"
        }
        else { Write-Warning "off: $(@($patch.Keys) -join ', '). Party Elephant Online in this app needs them: run again with -SiteSettings" }
    }
}

if (-not $SkipVerify) {
    Write-Host "== verify =="
    $ok = $false
    for ($i = 0; $i -lt 12 -and -not $ok; $i++) {
        Start-Sleep 5
        try { $h = Invoke-RestMethod -Uri "$PublicUrl$virtualPath/api/health" -TimeoutSec 60; $ok = $h.ok -eq $true } catch { }
    }
    if (-not $ok) { throw "$virtualPath/api/health does not answer" }
    Write-Host "  $virtualPath/api/health ok (version $($h.version), online = $($h.online))"
    if ($OnlineMode -and $h.online -ne $OnlineMode) { throw "$virtualPath/api/health reports online = $($h.online), not $OnlineMode" }
    if ($h.online -eq "local") {
        try { $oh = Invoke-RestMethod -Uri "$PublicUrl$virtualPath/api/online/health" -TimeoutSec 60; Write-Host "  $virtualPath/api/online/health ok = $($oh.ok) (served here)" }
        catch { throw "$virtualPath/api/online/health does not answer in local mode: $($_.Exception.Message)" }
    }
    # the phone page itself (a 200 alone is not enough: the "not deployed yet" placeholder also answers 200)
    $root = $null
    for ($i = 0; $i -lt 6; $i++) {
        try { $root = (Invoke-WebRequest -UseBasicParsing "$PublicUrl$virtualPath/" -TimeoutSec 60 -Headers @{ "Cache-Control" = "no-cache" }).Content } catch { }
        if ($root -match 'id="boot"') { break }
        Start-Sleep 5
    }
    if ($root -notmatch 'id="boot"') { throw "$virtualPath/ does not serve the phone page (got: $("$root".Substring(0, [Math]::Min(120, "$root".Length))))" }
    Write-Host "  $virtualPath/ serves the phone page"
    Write-Host "  $virtualPath/js/net/connection.js -> $(Test-Url "$PublicUrl$virtualPath/js/net/connection.js")"
    # Party Elephant Online: informational only (the service on aiservices reconnects by itself within about 30 s of the restart)
    try { $ts = Invoke-RestMethod -Uri "$PublicUrl$virtualPath/_tunnel/status" -TimeoutSec 30; Write-Host "  $virtualPath/_tunnel/status: connected $($ts.connected) ($($ts.connections) connections)" }
    catch { Write-Warning "$virtualPath/_tunnel/status does not answer: $($_.Exception.Message)" }
    if (-not (Assert-Neighbours "after:")) { throw "a neighbour app does not answer after the deploy: check now" }
}
