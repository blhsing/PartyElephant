<#
.SYNOPSIS
  Installs or updates the intranet entry of Party Elephant Online: the IIS application "Default Web Site/PartyElephant" on
  aiservices (http://aiservices/PartyElephant/), forwarding every request and WebSocket to the PartyElephantOnline service
  on 127.0.0.1:18130 (Install-Online.ps1).

.DESCRIPTION
  It runs AIServicesPortal's deploy\app-front\Install-AppFront.ps1 -App PartyElephant -Environment production, whose
  PartyElephant entry is an AnonymousApp (no Windows sign-in, no signed user header: the game signs players in itself with
  TMC accounts) with the AppFront proxy's WebSocket bridge, on the host's loopback (Node 127.0.0.1, port 18130, pod path
  PartyElephant). There is no staging environment. The application is not listed in the aiservices portal.
  Then it checks http://aiservices/PartyElephant/api/health (and, with -EchoTest, the WebSocket echo of the placeholder
  at ws://aiservices/PartyElephant/online/ws) from the PC that ran the installer.

  The AIServicesPortal checkout, the credential inventory and the route to aiservices are on the room b work PC; when
  -PortalRepo is not on this PC the script runs there through -RoomB (the git-ignored helper .local\roomb.ps1).

  powershell -NoProfile -ExecutionPolicy Bypass -File deploy\online\Install-OnlineFront.ps1 [-EchoTest]
  Undo (on aiservices, as administrator): Remove-WebApplication -Site 'Default Web Site' -Name PartyElephant;
  Remove-WebAppPool PartyElephant-front; remove D:\iis\wwwroot\PartyElephant and the location
  "Default Web Site/PartyElephant" from applicationHost.config (appcmd clear config ... /commit:apphost).
#>
param(
    [switch]$EchoTest,
    [switch]$CheckOnly,
    [string]$PortalRepo = 'D:\source\AIServicesPortal',
    [string]$RoomB = (Join-Path $PSScriptRoot '..\..\.local\roomb.ps1')
)
$ErrorActionPreference = 'Stop'

$job = @'
param([string]$PortalRepo, [bool]$EchoTest, [bool]$CheckOnly)
$ErrorActionPreference = 'Stop'
if (-not $CheckOnly) {
    & (Join-Path $PortalRepo 'deploy\app-front\Install-AppFront.ps1') -App PartyElephant -Environment production
}
$base = 'http://aiservices/PartyElephant'
$health = $null
$err = ''
# Direct, never through a proxy (Windows PowerShell 5.1 has no -NoProxy).
foreach ($i in 1..10) {
    try { $wc = New-Object Net.WebClient; $wc.Proxy = $null; $health = $wc.DownloadString("$base/api/health") | ConvertFrom-Json; break }
    catch { $err = $_.Exception.GetBaseException().Message; Start-Sleep -Seconds 2 }
}
"GET $base/api/health -> $(if ($health) { $health | ConvertTo-Json -Compress -Depth 4 } else { "failed: $err" })"
if ($EchoTest) {
    $ws = New-Object System.Net.WebSockets.ClientWebSocket
    $ws.Options.Proxy = $null
    $ct = [Threading.CancellationToken]::None
    $text = 'pe-online-echo-' + [guid]::NewGuid().ToString('N').Substring(0, 8)
    try {
        $ws.ConnectAsync([Uri]'ws://aiservices/PartyElephant/online/ws', $ct).Wait(15000) | Out-Null
        $bytes = [Text.Encoding]::UTF8.GetBytes($text)
        $ws.SendAsync((New-Object ArraySegment[byte] -ArgumentList (,$bytes)), 'Text', $true, $ct).Wait(10000) | Out-Null
        $buf = New-Object byte[] 4096
        $r = $ws.ReceiveAsync((New-Object ArraySegment[byte] -ArgumentList (,$buf)), $ct); $r.Wait(10000) | Out-Null
        $got = [Text.Encoding]::UTF8.GetString($buf, 0, $r.Result.Count)
        $ws.CloseAsync('NormalClosure', 'done', $ct).Wait(10000) | Out-Null
        "WS ws://aiservices/PartyElephant/online/ws -> echo $(if ($got -eq $text) { 'ok' } else { "MISMATCH '$got'" }), close $($ws.CloseStatus)"
    } catch { "WS ws://aiservices/PartyElephant/online/ws -> failed: $($_.Exception.GetBaseException().Message)" }
}
if (-not $health) { throw 'http://aiservices/PartyElephant/api/health did not answer' }
'@

if (Test-Path -LiteralPath "$PortalRepo\deploy\app-front\Install-AppFront.ps1") {
    & ([scriptblock]::Create($job)) -PortalRepo $PortalRepo -EchoTest ([bool]$EchoTest) -CheckOnly ([bool]$CheckOnly) | Out-Host
} else {
    if (-not (Test-Path -LiteralPath $RoomB)) { throw "No AIServicesPortal checkout at $PortalRepo and no room b helper at $RoomB" }
    $q = "'" + ($PortalRepo -replace "'", "''") + "'"
    & $RoomB -Command "& { $job } -PortalRepo $q -EchoTest `$$([bool]$EchoTest) -CheckOnly `$$([bool]$CheckOnly)" | Out-Host
}
