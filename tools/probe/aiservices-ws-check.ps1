# Checks, from aiservices (172.16.10.192), whether a WebSocket to the Azure probe (/_probe/ws) survives the company's
# Skyhigh proxy, and what an HTTP echo round trip through it costs (docs/AZURE_NETWORK_MEASUREMENTS.md). Runs on room b
# through the git-ignored helper .local\roomb.ps1, which opens a remote session to aiservices with the inventory row
# "aiservices local administrator" (read inside the script on room b, never printed). Read-only on aiservices.
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\probe\aiservices-ws-check.ps1 [-RoomB <path>]
param(
    [string]$Probe = "https://test-officialwebsite.azurewebsites.net/PartyElephant/_probe/",
    [string]$Proxy = "http://192.9.200.22:9090",
    [string]$Target = "172.16.10.192",
    [string]$CredentialsPath = 'D:\source\credentials\README.md',
    [string]$RoomB = (Join-Path $PSScriptRoot "..\..\.local\roomb.ps1")
)
$ErrorActionPreference = "Stop"
$remote = @'
$ErrorActionPreference = 'Stop'
$row = [IO.File]::ReadAllLines('__CREDS__', [Text.Encoding]::UTF8) | Where-Object { $_.StartsWith('| aiservices local administrator |') } | Select-Object -First 1
if (-not $row) { 'NOROW'; return }
$cells = $row.Split('|') | ForEach-Object { $_.Trim() }
$cred = New-Object System.Management.Automation.PSCredential($cells[5], (ConvertTo-SecureString $cells[6] -AsPlainText -Force))
$row = $null; $cells = $null
Invoke-Command -ComputerName '__TARGET__' -Credential $cred -Authentication Negotiate -ArgumentList '__PROBE__', '__PROXY__' -ScriptBlock {
    param($probe, $proxy)
    $ErrorActionPreference = 'Stop'
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
    "host: $env:COMPUTERNAME; PowerShell $($PSVersionTable.PSVersion); winhttp: " + ((netsh winhttp show proxy) -join ' ' -replace '\s+', ' ').Trim()
    function Stats($name, $rtts, $sent) {
        $s = @($rtts | Sort-Object)
        if ($s.Count -eq 0) { return "${name}: 0/$sent answered" }
        "${name}: $($s.Count)/$sent answered, min $([math]::Round($s[0])) ms, p50 $([math]::Round($s[[int][math]::Floor($s.Count * 0.5)])) ms, p90 $([math]::Round($s[[math]::Min($s.Count - 1, [int][math]::Floor($s.Count * 0.9))])) ms, max $([math]::Round($s[-1])) ms"
    }
    # 1. HTTP echo through Skyhigh (20 sequential requests)
    $wp = New-Object Net.WebProxy($proxy)
    $rtts = @(); $err = $null; $headers = $null
    for ($i = 0; $i -lt 20; $i++) {
        try {
            $req = [Net.HttpWebRequest]::Create($probe + "http?q=$i")
            $req.Proxy = $wp; $req.Timeout = 10000; $req.Headers['Cache-Control'] = 'no-cache'
            $sw = [Diagnostics.Stopwatch]::StartNew()
            $res = $req.GetResponse(); $null = (New-Object IO.StreamReader($res.GetResponseStream())).ReadToEnd(); $sw.Stop()
            if ($i -eq 0) { $headers = "via=$($res.Headers['Via']) server=$($res.Headers['Server'])" }
            $res.Close(); $rtts += $sw.Elapsed.TotalMilliseconds
        } catch { $err = $_.Exception.Message }
    }
    (Stats 'HTTP via Skyhigh' $rtts 20) + $(if ($err) { "; last error: $err" } else { '' }) + "; first response $headers"
    # 2. WebSocket through Skyhigh, then 3. WebSocket without a proxy
    foreach ($mode in 'via Skyhigh', 'direct (no proxy)') {
        $ws = New-Object Net.WebSockets.ClientWebSocket
        $ws.Options.Proxy = if ($mode -eq 'via Skyhigh') { $wp } else { New-Object Net.WebProxy }   # an empty WebProxy = direct
        $uri = [Uri]($probe.Replace('https://', 'wss://') + 'ws')
        $sw = [Diagnostics.Stopwatch]::StartNew()
        try {
            $ok = $ws.ConnectAsync($uri, [Threading.CancellationToken]::None).Wait(15000)
            if (-not $ok) { "WebSocket ${mode}: no answer within 15 s"; $ws.Abort(); continue }
            $connect = [math]::Round($sw.Elapsed.TotalMilliseconds)
            $rtts = @(); $buf = New-Object byte[] 512
            for ($i = 0; $i -lt 40; $i++) {
                $msg = [Text.Encoding]::UTF8.GetBytes("{`"s`":$i}")
                $t = [Diagnostics.Stopwatch]::StartNew()
                $ws.SendAsync((New-Object ArraySegment[byte] -ArgumentList (,$msg)), 'Text', $true, [Threading.CancellationToken]::None).Wait()
                $r = $ws.ReceiveAsync((New-Object ArraySegment[byte] -ArgumentList (,$buf)), [Threading.CancellationToken]::None)
                if (-not $r.Wait(5000)) { break }
                $rtts += $t.Elapsed.TotalMilliseconds
                Start-Sleep -Milliseconds 50
            }
            "WebSocket ${mode}: upgrade OK in $connect ms; " + (Stats 'echo' $rtts 40)
            try { $ws.CloseAsync('NormalClosure', '', [Threading.CancellationToken]::None).Wait(3000) | Out-Null } catch { }
        } catch {
            $e = $_.Exception; while ($e.InnerException) { $e = $e.InnerException }
            "WebSocket ${mode}: FAILED after $([math]::Round($sw.Elapsed.TotalMilliseconds)) ms: $($e.GetType().Name): $($e.Message)"
        } finally { $ws.Dispose() }
    }
}
'@
$remote = $remote.Replace('__CREDS__', $CredentialsPath).Replace('__TARGET__', $Target).Replace('__PROBE__', $Probe).Replace('__PROXY__', $Proxy)
& $RoomB -Command $remote
