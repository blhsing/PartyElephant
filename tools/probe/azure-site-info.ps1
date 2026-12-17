# Prints where the Azure app runs and how it is set up (docs/AZURE_NETWORK_MEASUREMENTS.md): the site's region, its App
# Service plan (SKU, workers, region) and the site settings the game server needs (WebSockets, Always On, ARR affinity,
# HTTP/2). Read-only. Token: deploy\Get-AzureToken.ps1 (never printed).
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\probe\azure-site-info.ps1 [-RoomB <path to .local\roomb.ps1>]
param(
    [string]$ResourceGroup = "OfficialWebsite",
    [string]$Site = "test-officialWebSite",
    [string]$Subscription = $env:PE_AZURE_SUBSCRIPTION,
    [string]$RoomB = (Join-Path $PSScriptRoot "..\..\.local\roomb.ps1")
)
$ErrorActionPreference = "Stop"
if (-not $Subscription) {
    $cfg = Join-Path (Split-Path $RoomB) "azure.json"
    if (Test-Path -LiteralPath $cfg) { $Subscription = (Get-Content -Raw -LiteralPath $cfg | ConvertFrom-Json).subscription }
}
if (-not $Subscription) { throw "Azure subscription id missing (-Subscription, PE_AZURE_SUBSCRIPTION or .local\azure.json)" }
$token = & (Join-Path $PSScriptRoot "..\..\deploy\Get-AzureToken.ps1") -RoomB $RoomB
$auth = @{ Authorization = "Bearer $token" }
$siteUrl = "https://management.azure.com/subscriptions/$Subscription/resourceGroups/$ResourceGroup/providers/Microsoft.Web/sites/$Site"
$s = Invoke-RestMethod -Uri "$siteUrl`?api-version=2023-12-01" -Headers $auth
$c = (Invoke-RestMethod -Uri "$siteUrl/config/web?api-version=2023-12-01" -Headers $auth).properties
$plan = Invoke-RestMethod -Uri "https://management.azure.com$($s.properties.serverFarmId)?api-version=2023-12-01" -Headers $auth
$planSites = @((Invoke-RestMethod -Uri "https://management.azure.com$($s.properties.serverFarmId)/sites?api-version=2023-12-01" -Headers $auth).value)
[ordered]@{
    site              = $s.name
    region            = $s.location
    state             = $s.properties.state
    defaultHostName   = $s.properties.defaultHostName
    plan              = $plan.name
    planRegion        = $plan.location
    planSku           = "$($plan.sku.name) ($($plan.sku.tier))"
    planWorkers       = $plan.properties.numberOfWorkers
    planMaxWorkers    = $plan.properties.maximumNumberOfWorkers
    planKind          = $plan.kind
    sitesOnPlan       = ($planSites | ForEach-Object { $_.name }) -join ", "
    webSocketsEnabled = $c.webSocketsEnabled
    alwaysOn          = $c.alwaysOn
    http20Enabled     = $c.http20Enabled
    use32BitWorker    = $c.use32BitWorkerProcess
    clientAffinity    = $s.properties.clientAffinityEnabled
    netFramework      = $c.netFrameworkVersion
    virtualApps       = ($c.virtualApplications | ForEach-Object { $_.virtualPath }) -join ", "
} | ConvertTo-Json
