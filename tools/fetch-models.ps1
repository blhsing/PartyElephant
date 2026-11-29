# Party Elephant: download the pinned ML model files into models\ (git-ignored) and verify their SHA-256.
# Pure ASCII (Windows PowerShell 5.1 and PowerShell 7).
#
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\fetch-models.ps1 [-Force]
#
# Downloads are untrusted data: each goes into a fresh empty folder under %TEMP%, is checked against the pinned
# SHA-256 and size, and only then moved into models\. Nothing downloaded is ever executed. See docs\MODELS.md.
[CmdletBinding()]
param([switch]$Force)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$models = Join-Path $root 'models'

# name, url, sha256, size (bytes)
$pinned = @(
    @{ Name = 'isnet-general-use.onnx'
       Url = 'https://github.com/danielgatis/rembg/releases/download/v0.0.0/isnet-general-use.onnx'
       Sha256 = '60920e99c45464f2ba57bee2ad08c919a52bbf852739e96947fbb4358c0d964a'
       Size = 178648008 }
)

function Get-Sha256([string]$path) { (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant() }

New-Item -ItemType Directory -Force -Path $models | Out-Null
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
$failed = 0
foreach ($m in $pinned) {
    $dest = Join-Path $models $m.Name
    if (-not $Force -and (Test-Path -LiteralPath $dest) -and (Get-Sha256 $dest) -eq $m.Sha256) {
        Write-Host "ok       $($m.Name) (already present, hash verified)"
        continue
    }
    $tmp = Join-Path ([IO.Path]::GetTempPath()) ("pe_models_" + [Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $tmp | Out-Null
    try {
        $file = Join-Path $tmp $m.Name
        Write-Host "download $($m.Name) ($([math]::Round($m.Size / 1MB)) MB)"
        $old = $ProgressPreference; $ProgressPreference = 'SilentlyContinue'  # PS 5.1 progress bar is very slow
        try { Invoke-WebRequest -Uri $m.Url -OutFile $file -UseBasicParsing } finally { $ProgressPreference = $old }
        $len = (Get-Item -LiteralPath $file).Length
        $hash = Get-Sha256 $file
        if ($len -ne $m.Size -or $hash -ne $m.Sha256) {
            Write-Host "FAILED   $($m.Name): size $len, sha256 $hash (expected $($m.Size), $($m.Sha256))" -ForegroundColor Red
            $failed++
            continue
        }
        Move-Item -LiteralPath $file -Destination $dest -Force
        Write-Host "ok       $($m.Name) (sha256 verified)"
    } finally {
        Remove-Item -LiteralPath $tmp -Recurse -Force -ErrorAction SilentlyContinue
    }
}
if ($failed -gt 0) { Write-Host "$failed model file(s) failed verification" -ForegroundColor Red; exit 1 }
exit 0
