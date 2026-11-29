# Returns an Azure Resource Manager access token (also accepted by Kudu) for the deploy scripts.
# Uses a local Azure CLI when one is signed in. Otherwise it asks the Azure CLI on the DeskFerry "room b" PC
# (signed in as the App Service owner) through .local\roomb.ps1. Over WinRM the CLI's Windows broker (WAM) cannot
# reach the sign-in, so the call runs once as a short-lived scheduled task in the signed-in user's interactive
# session (headless, no window), writes the token to a file only that user can read, and the file is deleted at
# once. The token is returned to the caller in memory and never printed.
param([string]$RoomB = (Join-Path $PSScriptRoot "..\.local\roomb.ps1"))
$ErrorActionPreference = "Stop"

if (Get-Command az -ErrorAction SilentlyContinue) {
    $t = az account get-access-token --query accessToken -o tsv 2>$null
    if ($LASTEXITCODE -eq 0 -and $t) { return $t.Trim() }
}
if (-not (Test-Path -LiteralPath $RoomB)) { throw "No signed-in Azure CLI here and no room b helper at $RoomB" }

$remote = @'
$name = "PE-aztoken-" + [guid]::NewGuid().ToString("N").Substring(0, 8)
$dir = Join-Path $env:LOCALAPPDATA "pe-aztoken"
New-Item -ItemType Directory -Force $dir | Out-Null
$out = Join-Path $dir "$name.txt"
$ps = "`$t = az account get-access-token --query accessToken -o tsv; Set-Content -LiteralPath '$out' -Value `$t -NoNewline"
$enc = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($ps))
$a = New-ScheduledTaskAction -Execute "conhost.exe" -Argument "--headless powershell.exe -NoProfile -WindowStyle Hidden -EncodedCommand $enc"
$p = New-ScheduledTaskPrincipal -UserId (whoami) -LogonType Interactive
Register-ScheduledTask -TaskName $name -Action $a -Principal $p | Out-Null
try {
    Start-ScheduledTask -TaskName $name
    for ($i = 0; $i -lt 90 -and -not (Test-Path $out); $i++) { Start-Sleep 1 }
    Start-Sleep 1
} finally { Unregister-ScheduledTask -TaskName $name -Confirm:$false }
if (Test-Path $out) { $t = Get-Content $out -Raw; Remove-Item $out -Force; "TOKEN:" + $t } else { "NOTOKEN" }
'@
$result = & $RoomB -Command $remote | Where-Object { $_ -like "TOKEN:*" } | Select-Object -First 1
if (-not $result -or $result.Length -lt 100) { throw "Could not get an Azure token from room b (is the user signed in there and az logged in?)" }
return $result.Substring(6).Trim()
