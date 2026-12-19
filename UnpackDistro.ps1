param(
    [Parameter(Mandatory = $true)][string]$DistroPath,
    [Parameter(Mandatory = $true)][string]$OutputDir,
    [Parameter(Mandatory = $true)][string]$ExpectedSha256,
    [string]$ExpectedVersion = "2.0.101321"
)

$ErrorActionPreference = "Stop"

function Get-FileSha256([string]$path) {
    $sha = [System.Security.Cryptography.SHA256]::Create()
    $fs = [System.IO.File]::OpenRead($path)
    try {
        return ([BitConverter]::ToString($sha.ComputeHash($fs)) -replace '-', '').ToLowerInvariant()
    } finally {
        $fs.Dispose()
        $sha.Dispose()
    }
}

$actualHash = Get-FileSha256 $DistroPath
if ($actualHash -ne $ExpectedSha256.ToLowerInvariant()) {
    throw "SHA-256 mismatch for $DistroPath : expected $ExpectedSha256, got $actualHash"
}

$tarPath = Join-Path ([System.IO.Path]::GetTempPath()) ("phoenix-distro-" + [Guid]::NewGuid().ToString("N") + ".tar")
$stageDir = $OutputDir + ".staging-" + [Guid]::NewGuid().ToString("N")

try {
    Write-Host "Decompressing Brotli archive: $DistroPath"
    $inFs = [System.IO.File]::OpenRead($DistroPath)
    try {
        $br = [System.IO.Compression.BrotliStream]::new($inFs, [System.IO.Compression.CompressionMode]::Decompress)
        try {
            $outFs = [System.IO.File]::Create($tarPath)
            try {
                $br.CopyTo($outFs)
            } finally {
                $outFs.Dispose()
            }
        } finally {
            $br.Dispose()
        }
    } finally {
        $inFs.Dispose()
    }

    New-Item -ItemType Directory -Force -Path $stageDir | Out-Null
    Write-Host "Extracting files/ from tar archive..."
    & "$env:SystemRoot\System32\tar.exe" -xf $tarPath -C $stageDir --strip-components=1 files
    if ($LASTEXITCODE -ne 0) {
        throw "tar.exe exited with code $LASTEXITCODE"
    }

    $discordExe = Join-Path $stageDir "Discord.exe"
    if (-not (Test-Path $discordExe)) {
        throw "Discord.exe not found in extracted package."
    }

    $ver = (Get-Item $discordExe).VersionInfo.FileVersion
    if ($ver -ne $ExpectedVersion) {
        throw "Discord.exe version mismatch: expected $ExpectedVersion, got $ver"
    }

    if (Test-Path $OutputDir) {
        Remove-Item $OutputDir -Recurse -Force
    }
    Move-Item -Path $stageDir -Destination $OutputDir
    Write-Host "Extracted Phoenix $ver to $OutputDir"
} finally {
    if (Test-Path $tarPath) { Remove-Item $tarPath -Force -ErrorAction SilentlyContinue }
    if (Test-Path $stageDir) { Remove-Item $stageDir -Recurse -Force -ErrorAction SilentlyContinue }
}
