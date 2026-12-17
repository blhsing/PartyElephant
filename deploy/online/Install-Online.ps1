<#
.SYNOPSIS
  Installs or updates PartyElephantOnline on aiservices (172.16.10.192): the Windows service that runs the perpetual online
  game (docs/ONLINE_SERVICE_PLAN.md, docs/ONLINE_CONTRACT.md), modelled on AIServicesPortal's Install-DirectoryLookup.ps1.

.DESCRIPTION
  1. Publishes src/PartyElephant.Online self-contained for win-x64 on this PC (-Placeholder: deploy/online/placeholder, a
     stand-in with the same assembly name that answers /PartyElephant/api/health and echoes WebSockets at
     /PartyElephant/online/ws) and zips it. -Package installs an existing zip of a publish folder instead.
  2. Over PowerShell remoting with the credential inventory row "aiservices local administrator" (column 5 user, column 6
     password), takes D:\PartyElephantOnline\install.lock on aiservices (one install at a time; a lock older than 30 minutes
     is stale), copies the zip there (every hop - laptop to room b, room b to aiservices - is checked against the package's
     size and SHA-256 and tried up to 3 times; each run stages under its own name), unpacks it to app.new beside the
     running version and checks it, and only then stops the service, swaps app.new in for D:\PartyElephantOnline\app (a
     damaged package never leaves the service stopped without an app) and registers the service
     (virtual account NT SERVICE\PartyElephantOnline; automatic, restart on failure) with its environment
     (ASPNETCORE_URLS=http://127.0.0.1:18130, PE_ONLINE_DATA, DOTNET_ENVIRONMENT=Production).
  3. Writes C:\ProgramData\AIServices\PartyElephantOnline\secrets.json from the inventory (Directory:Key, Tts:Key,
     Internet:Key, Host:Key, Cookie:Key; other sections already in the file, such as Writer, are kept). The data folder
     belongs to Administrators and SYSTEM, the service may modify it (SQLite, logs); secrets.json is readable only by
     Administrators, SYSTEM and the service. No key is ever printed.
  4. Starts the service and checks http://127.0.0.1:18130/PartyElephant/api/health on aiservices.
  No firewall rule: Kestrel listens on loopback only and is reached through IIS (Install-OnlineFront.ps1). Port 18130 is
  outside every NodePort in use and is listed with the host services in AIServicesPortal docs/ARCHITECTURE.md.

  Where it runs: the inventory (D:\source\credentials\README.md) and the route to aiservices are on the room b work PC,
  the .NET 10 SDK and this checkout on the laptop. When the inventory is not on this PC the script publishes here and does
  the rest on room b through -RoomB (the git-ignored helper .local\roomb.ps1, which also copies files with -CopyFrom/-CopyTo).

  powershell -NoProfile -ExecutionPolicy Bypass -File deploy\online\Install-Online.ps1               # the real service
  powershell -NoProfile -ExecutionPolicy Bypass -File deploy\online\Install-Online.ps1 -Placeholder  # smoke-test stand-in
  powershell -NoProfile -ExecutionPolicy Bypass -File deploy\online\Install-Online.ps1 -Mode bridge  # after the game moved to Azure
  -Mode bridge (docs/INTRANET_BRIDGE.md): the same service and package run as the intranet bridge agent and the intranet TV
  relay (service environment PEONLINE_Online__Mode=bridge): no game loop, no sign-in, no player API. -Mode game (the default)
  removes that setting again.
  Undo: Install-Online.ps1 -Uninstall (removes the service and D:\PartyElephantOnline; keeps the data folder unless
  -RemoveData is given).
#>
param(
    [switch]$Placeholder,
    [string]$Package,
    [switch]$Uninstall,
    [switch]$RemoveData,
    [int]$Port = 18130,
    [ValidateSet('game', 'bridge')][string]$Mode = 'game',
    [string]$CredentialsPath = 'D:\source\credentials\README.md',
    [string]$Target = '172.16.10.192',
    [string]$RoomB = (Join-Path $PSScriptRoot '..\..\.local\roomb.ps1'),
    [string]$RoomBStaging = 'D:\temp\partyelephant-online'
)
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path

# The part that runs where the inventory is (this PC or room b). Values are passed as parameters; it reads the secrets itself.
$installer = @'
param([string]$Zip, [int]$Port, [string]$Mode, [string]$CredentialsPath, [string]$Target, [bool]$Uninstall, [bool]$RemoveData,
      [string]$Sha256, [long]$Length, [string]$RunId)
$ErrorActionPreference = 'Stop'
if (-not $Uninstall) {
    # the package as it arrived here (the copy from the laptop to room b has truncated a zip before)
    $here = Get-Item -LiteralPath $Zip
    $hereHash = (Get-FileHash -LiteralPath $Zip -Algorithm SHA256).Hash
    if ($Sha256 -and ($here.Length -ne $Length -or $hereHash -ne $Sha256)) { throw "The package at $Zip is damaged ($($here.Length) bytes, expected $Length); nothing was changed on $Target." }
}
$lines = [IO.File]::ReadAllLines($CredentialsPath, [Text.Encoding]::UTF8)
function Get-Cell([string]$name, [int]$cell, [switch]$Optional) {
    $row = $lines | Where-Object { $_.StartsWith("| $name |") } | Select-Object -First 1
    if (-not $row) { if ($Optional) { return $null }; throw "No '$name' row in $CredentialsPath" }
    $value = ($row.Split('|') | ForEach-Object { $_.Trim() })[$cell]
    if ($Optional -and ($value -eq '-' -or -not $value)) { return $null }
    $value
}
$cred = New-Object System.Management.Automation.PSCredential((Get-Cell 'aiservices local administrator' 5),
    (ConvertTo-SecureString (Get-Cell 'aiservices local administrator' 6) -AsPlainText -Force))
# Secrets for the service: inventory row -> secrets.json section. A missing row leaves that key out (the service reports it).
$secretRows = [ordered]@{
    Directory = 'aiservices directory lookup key (partyelephant)'
    Tts       = 'Qwen3-TTS speech service key (PartyElephant)'
    Internet  = 'PartyElephant prod internet tunnel key'
    Host      = 'PartyElephant online host key'
    Cookie    = 'PartyElephant online cookie key'
}
$secrets = @{}
$missing = @()
foreach ($section in $secretRows.Keys) {
    $v = if ($Uninstall) { $null } else { Get-Cell $secretRows[$section] 6 -Optional }
    if ($v) { $secrets[$section] = $v } elseif (-not $Uninstall) { $missing += $secretRows[$section] }
}
if ($missing) { "warning: no inventory value for: $($missing -join '; ')" }

if (-not $RunId) { $RunId = [guid]::NewGuid().ToString('N').Substring(0, 12) }
$session = New-PSSession -ComputerName $Target -Credential $cred -Authentication Negotiate
$locked = $false
$incoming = "D:\PartyElephantOnline\incoming\$RunId.zip"
try {
    # One install at a time: D:\PartyElephantOnline\install.lock (created exclusively; one older than 30 minutes is stale).
    $lock = Invoke-Command -Session $session -ArgumentList $RunId, $env:COMPUTERNAME -ScriptBlock {
        param([string]$RunId, [string]$From)
        $path = 'D:\PartyElephantOnline\install.lock'
        New-Item -ItemType Directory -Path 'D:\PartyElephantOnline' -Force | Out-Null
        foreach ($try in 1, 2) {
            try {
                $f = [IO.File]::Open($path, 'CreateNew', 'Write', 'None')
                $w = New-Object IO.StreamWriter($f); $w.Write("$RunId from $From since $((Get-Date).ToString('s'))"); $w.Dispose()
                return 'ok'
            } catch {
                if (-not (Test-Path -LiteralPath $path)) { throw }      # not "it exists": a real failure
                $item = Get-Item -LiteralPath $path -ErrorAction SilentlyContinue
                if ($try -eq 1 -and $item -and ((Get-Date) - $item.LastWriteTime).TotalMinutes -gt 30) { Remove-Item -LiteralPath $path -Force; continue }
                return 'busy: ' + (Get-Content -LiteralPath $path -Raw -ErrorAction SilentlyContinue)
            }
        }
    }
    if ($lock -ne 'ok') { throw "Another install of PartyElephantOnline is running on $Target ($lock); nothing was changed." }
    $locked = $true

    if (-not $Uninstall) {
        Invoke-Command -Session $session -ScriptBlock { New-Item -ItemType Directory -Path 'D:\PartyElephantOnline\incoming' -Force | Out-Null }
        # copy, then check size and SHA-256 there; up to 3 tries
        foreach ($try in 1..3) {
            $got = 'nothing'
            try {
                Copy-Item -LiteralPath $Zip -Destination $incoming -ToSession $session -Force
                $got = Invoke-Command -Session $session -ArgumentList $incoming -ScriptBlock {
                    param([string]$p) "$((Get-Item -LiteralPath $p).Length) $((Get-FileHash -LiteralPath $p -Algorithm SHA256).Hash)" }
            } catch { $got = "error: $($_.Exception.Message)" }
            if ($got -eq "$((Get-Item -LiteralPath $Zip).Length) $hereHash") { "package copied to $Target and verified (SHA-256 $($hereHash.Substring(0, 12))...)"; break }
            "copy to $Target, try $try of 3: got $got"
            if ($try -eq 3) { throw "The package did not arrive whole on $Target after 3 tries; nothing was changed." }
        }
    }
    Invoke-Command -Session $session -ArgumentList $Port, $secrets, $Uninstall, $RemoveData, $incoming, $Mode -ScriptBlock {
        param([int]$Port, [hashtable]$Secrets, [bool]$Uninstall, [bool]$RemoveData, [string]$Incoming, [string]$Mode)
        $ErrorActionPreference = 'Stop'
        $ProgressPreference = 'SilentlyContinue'
        $name = 'PartyElephantOnline'
        $account = "NT SERVICE\$name"
        $root = 'D:\PartyElephantOnline'
        $appDir = Join-Path $root 'app'
        $data = Join-Path $env:ProgramData "AIServices\$name"
        $secretsPath = Join-Path $data 'secrets.json'

        $service = Get-Service $name -ErrorAction SilentlyContinue
        function Stop-Online { if ($service -and (Get-Service $name).Status -ne 'Stopped') { Stop-Service $name -Force; (Get-Service $name).WaitForStatus('Stopped', '00:00:30') } }
        if ($Uninstall) {
            Stop-Online
            if ($service) { & sc.exe delete $name | Out-Null; "service $name deleted" }
            if (Test-Path -LiteralPath $root) { Remove-Item -LiteralPath $root -Recurse -Force; "$root removed" }
            if ($RemoveData -and (Test-Path -LiteralPath $data)) { Remove-Item -LiteralPath $data -Recurse -Force; "$data removed" }
            "INSTALL OK"
            return
        }
        $busy = Get-NetTCPConnection -State Listen -LocalPort $Port -ErrorAction SilentlyContinue |
            Where-Object { (Get-Process -Id $_.OwningProcess -ErrorAction SilentlyContinue).ProcessName -ne 'PartyElephant.Online' }
        if ($busy) { throw "Port $Port is already in use on this host (pid $($busy[0].OwningProcess)); not installing." }

        # The new version is unpacked beside the running one (app.new) and checked; only then is the service stopped and the
        # folders swapped, so a damaged package never leaves the service stopped without an app.
        # Expand-Archive does not load in the nested remote session on aiservices; ZipFile does.
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        $newDir = Join-Path $root 'app.new'
        $oldDir = Join-Path $root 'app.old'
        try {
            if (Test-Path -LiteralPath $newDir) { Remove-Item -LiteralPath $newDir -Recurse -Force }
            [IO.Compression.ZipFile]::ExtractToDirectory($Incoming, $newDir)
        } catch { throw "The package could not be unpacked ($($_.Exception.Message)); the running service was not touched." }
        finally { Remove-Item -LiteralPath $Incoming -Force -ErrorAction SilentlyContinue }
        if (-not (Test-Path -LiteralPath (Join-Path $newDir 'PartyElephant.Online.exe'))) {
            Remove-Item -LiteralPath $newDir -Recurse -Force
            throw "The package has no PartyElephant.Online.exe; the running service was not touched."
        }
        # The service restarts itself on failure (sc failure, below); an unclean exit while stopping would start a fresh copy from
        # app\ and lock the folder. Pause the recovery actions during the swap; they are set again below.
        if ($service) { & sc.exe failure $name reset= 86400 actions= '""' | Out-Null }
        Stop-Online
        if (Test-Path -LiteralPath $oldDir) { Remove-Item -LiteralPath $oldDir -Recurse -Force }
        # Wait until nothing runs from app\ (our own PartyElephant.Online.exe only, by PID), then swap, retrying a locked folder.
        $swapped = $false
        for ($try = 0; $try -lt 20 -and -not $swapped; $try++) {
            Get-CimInstance Win32_Process -Filter "Name='PartyElephant.Online.exe'" |
                Where-Object { $_.ExecutablePath -and $_.ExecutablePath.StartsWith($appDir + '\', [StringComparison]::OrdinalIgnoreCase) } |
                ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
            try {
                if (Test-Path -LiteralPath $appDir) { Rename-Item -LiteralPath $appDir -NewName 'app.old' -ErrorAction Stop }
                $swapped = $true
            } catch { Start-Sleep -Seconds 3 }
        }
        if (-not $swapped) {
            Remove-Item -LiteralPath $newDir -Recurse -Force -ErrorAction SilentlyContinue
            Start-Service -Name $name -ErrorAction SilentlyContinue
            throw "app\ stayed locked for 60 s; the old version was started again and nothing was changed."
        }
        Rename-Item -LiteralPath $newDir -NewName 'app'
        Remove-Item -LiteralPath $oldDir -Recurse -Force -ErrorAction SilentlyContinue
        $exe = Join-Path $appDir 'PartyElephant.Online.exe'

        if (-not $service) {
            & sc.exe create $name binPath= "`"$exe`"" start= auto obj= $account DisplayName= "Party Elephant Online (aiservices:$Port)" | Out-Null
            if ($LASTEXITCODE -ne 0) { throw "sc.exe create failed ($LASTEXITCODE)" }
            & sc.exe description $name 'Party Elephant Online: the perpetual online party game behind http://aiservices/PartyElephant/ (Kestrel on 127.0.0.1 only; repo blhsing/PartyElephant, deploy/online).' | Out-Null
            & sc.exe failure $name reset= 86400 actions= restart/5000/restart/5000/restart/30000 | Out-Null
            & sc.exe failureflag $name 1 | Out-Null
        } else {
            & sc.exe config $name binPath= "`"$exe`"" start= auto obj= $account | Out-Null
            # the recovery actions paused for the swap (above)
            & sc.exe failure $name reset= 86400 actions= restart/5000/restart/5000/restart/30000 | Out-Null
        }
        # Service environment (REG_MULTI_SZ): loopback address, data folder, production settings.
        $environment = @("ASPNETCORE_URLS=http://127.0.0.1:$Port", "PE_ONLINE_DATA=$data", 'DOTNET_ENVIRONMENT=Production', 'ASPNETCORE_ENVIRONMENT=Production')
        # -Mode bridge: the intranet bridge agent and TV relay instead of the game (docs/INTRANET_BRIDGE.md)
        if ($Mode -eq 'bridge') { $environment += 'PEONLINE_Online__Mode=bridge' }
        Set-ItemProperty -Path "HKLM:\SYSTEM\CurrentControlSet\Services\$name" -Name Environment -Type MultiString -Value $environment

        # Data folder: Administrators and SYSTEM full control, the service modifies (SQLite, logs).
        New-Item -ItemType Directory -Path (Join-Path $data 'logs') -Force | Out-Null
        $inherit = [System.Security.AccessControl.InheritanceFlags]'ContainerInherit, ObjectInherit'
        $none = [System.Security.AccessControl.PropagationFlags]::None
        $acl = New-Object System.Security.AccessControl.DirectorySecurity
        $acl.SetAccessRuleProtection($true, $false)
        foreach ($id in 'BUILTIN\Administrators', 'NT AUTHORITY\SYSTEM') {
            $acl.AddAccessRule((New-Object System.Security.AccessControl.FileSystemAccessRule($id, 'FullControl', $inherit, $none, 'Allow')))
        }
        $acl.AddAccessRule((New-Object System.Security.AccessControl.FileSystemAccessRule($account, 'Modify', $inherit, $none, 'Allow')))
        Set-Acl -LiteralPath $data -AclObject $acl

        # secrets.json: the inventory's keys over whatever else the file holds (e.g. Writer:*). Read-only for the service.
        $doc = [ordered]@{}
        if (Test-Path -LiteralPath $secretsPath) {
            (Get-Content -LiteralPath $secretsPath -Raw | ConvertFrom-Json).PSObject.Properties | ForEach-Object { $doc[$_.Name] = $_.Value }
        }
        foreach ($section in $Secrets.Keys) { $doc[$section] = [ordered]@{ Key = $Secrets[$section] } }
        [IO.File]::WriteAllText($secretsPath, ($doc | ConvertTo-Json -Depth 6), (New-Object Text.UTF8Encoding($false)))
        $fileAcl = New-Object System.Security.AccessControl.FileSecurity
        $fileAcl.SetAccessRuleProtection($true, $false)
        foreach ($id in 'BUILTIN\Administrators', 'NT AUTHORITY\SYSTEM') {
            $fileAcl.AddAccessRule((New-Object System.Security.AccessControl.FileSystemAccessRule($id, 'FullControl', 'Allow')))
        }
        $fileAcl.AddAccessRule((New-Object System.Security.AccessControl.FileSystemAccessRule($account, 'Read', 'Allow')))
        Set-Acl -LiteralPath $secretsPath -AclObject $fileAcl
        "secrets.json sections: $(($doc.Keys | Sort-Object) -join ', ')"

        Start-Service $name
        $health = $null
        foreach ($i in 1..30) {
            Start-Sleep -Seconds 1
            try { $wc = New-Object Net.WebClient; $wc.Proxy = $null; $health = $wc.DownloadString("http://127.0.0.1:$Port/PartyElephant/api/health") | ConvertFrom-Json; break } catch { }
        }
        $ws = Get-CimInstance Win32_Process -Filter "Name = 'PartyElephant.Online.exe'" | Select-Object -First 1
        "$name $((Get-Service $name).Status) on 127.0.0.1:$Port (mode $Mode); health: $(if ($health) { $health | ConvertTo-Json -Compress -Depth 4 } else { 'no answer' })"
        if ($ws) { "memory: $([int]((Get-Process -Id $ws.ProcessId).WorkingSet64 / 1MB)) MB" }
        if (-not $health) { throw "PartyElephantOnline did not answer /PartyElephant/api/health" }
        "INSTALL OK"
    }
} finally {
    if ($locked) {
        Invoke-Command -Session $session -ArgumentList $RunId, $incoming -ScriptBlock {
            param([string]$RunId, [string]$Incoming)
            Remove-Item -LiteralPath $Incoming -Force -ErrorAction SilentlyContinue
            $path = 'D:\PartyElephantOnline\install.lock'
            if ((Get-Content -LiteralPath $path -Raw -ErrorAction SilentlyContinue) -like "$RunId *") { Remove-Item -LiteralPath $path -Force }
        }
    }
    Remove-PSSession $session
}
'@

$zip = $null
$scratch = Join-Path $env:TEMP ('pe-online-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $scratch | Out-Null
try {
    if (-not $Uninstall) {
        if ($Package) {
            $zip = (Resolve-Path -LiteralPath $Package).Path
        } else {
            $project = if ($Placeholder) { Join-Path $repo 'deploy\online\placeholder\PartyElephant.Online.Placeholder.csproj' }
                       else { Join-Path $repo 'src\PartyElephant.Online\PartyElephant.Online.csproj' }
            if (-not (Test-Path -LiteralPath $project)) { throw "$project not found (is src/PartyElephant.Online on this branch yet? -Placeholder installs the stand-in)" }
            if (-not $Placeholder -and (& git -C $repo status --porcelain -- src/PartyElephant.Online src/PartyElephant.Core web/play)) {
                Write-Warning 'src/PartyElephant.Online, Core or web/play have uncommitted changes; they are shipped as they are.'
            }
            $app = Join-Path $scratch 'app'
            & dotnet publish $project -c Release -r win-x64 --self-contained true -o $app --nologo -v q
            if ($LASTEXITCODE -ne 0) { throw 'publish failed' }
            if (-not (Test-Path -LiteralPath (Join-Path $app 'PartyElephant.Online.exe'))) { throw 'publish produced no PartyElephant.Online.exe' }
            $zip = Join-Path $scratch 'app.zip'
            Compress-Archive -Path (Join-Path $app '*') -DestinationPath $zip
        }
        "package: $zip ($([int]((Get-Item -LiteralPath $zip).Length / 1MB)) MB)"
    }
    # Every hop is checked against the package's size and SHA-256; every run stages under its own name, so two installs
    # started at once cannot overwrite each other's package (the lock on aiservices then lets only one of them in).
    $runId = [guid]::NewGuid().ToString('N').Substring(0, 12)
    $length = if ($zip) { (Get-Item -LiteralPath $zip).Length } else { 0 }
    $sha = if ($zip) { (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash } else { '' }

    if (Test-Path -LiteralPath $CredentialsPath) {
        & ([scriptblock]::Create($installer)) -Zip $zip -Port $Port -Mode $Mode -CredentialsPath $CredentialsPath -Target $Target `
            -Uninstall ([bool]$Uninstall) -RemoveData ([bool]$RemoveData) -Sha256 $sha -Length $length -RunId $runId 2>&1 | Tee-Object -Variable out | Out-Host
    } else {
        if (-not (Test-Path -LiteralPath $RoomB)) { throw "No inventory at $CredentialsPath and no room b helper at $RoomB" }
        $q = { param($s) "'" + ($s -replace "'", "''") + "'" }
        $stage = "$RoomBStaging\$runId"
        $remoteZip = "$stage\app.zip"
        if (-not $Uninstall) {
            & $RoomB -Command "New-Item -ItemType Directory -Path $(& $q $stage) -Force | Out-Null" | Out-Null
            foreach ($try in 1..3) {
                $got = 'nothing'
                try {
                    & $RoomB -CopyFrom $zip -CopyTo $remoteZip
                    $got = & $RoomB -Command "`$i = Get-Item -LiteralPath $(& $q $remoteZip); `"`$(`$i.Length) `$((Get-FileHash -LiteralPath $(& $q $remoteZip) -Algorithm SHA256).Hash)`""
                } catch { $got = "error: $($_.Exception.Message)" }
                if ("$got" -eq "$length $sha") { "package copied to room b and verified"; break }
                "copy to room b, try $try of 3: got $got"
                if ($try -eq 3) {
                    & $RoomB -Command "Remove-Item -LiteralPath $(& $q $stage) -Recurse -Force -ErrorAction SilentlyContinue" | Out-Null
                    throw "The package did not arrive whole on room b after 3 tries; nothing was changed on $Target."
                }
            }
        }
        $call = "try { & { $installer } -Zip $(& $q $remoteZip) -Port $Port -Mode $Mode -CredentialsPath $(& $q $CredentialsPath) -Target $(& $q $Target) " +
            "-Uninstall `$$([bool]$Uninstall) -RemoveData `$$([bool]$RemoveData) -Sha256 $(& $q $sha) -Length $length -RunId $(& $q $runId) } " +
            "finally { Remove-Item -LiteralPath $(& $q $stage) -Recurse -Force -ErrorAction SilentlyContinue }"
        & $RoomB -Command $call 2>&1 | Tee-Object -Variable out | Out-Host
    }
    if (-not ($out | Where-Object { "$_" -eq 'INSTALL OK' })) { throw 'The install on aiservices did not finish (see the errors above).' }
} finally {
    if (Test-Path -LiteralPath $scratch) { Remove-Item -LiteralPath $scratch -Recurse -Force }
}
