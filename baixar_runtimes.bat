<# :
@echo off
setlocal
title ZONE - Baixar Runtimes (AMD FSR, Intel XeSS, D3D12)
set "ROOT=%~dp0"
if "%ROOT:~-1%"=="\" set "ROOT=%ROOT:~0,-1%"
powershell -NoProfile -ExecutionPolicy Bypass -Command "Invoke-Expression (([System.IO.File]::ReadAllText('%~f0') -split ('#__PS_' + 'CODE__'), 2)[1])"
if "%~1"=="" pause
exit /b %ERRORLEVEL%
#>
#__PS_CODE__

$ErrorActionPreference = 'Stop'
$root = $env:ROOT
$binDir = Join-Path $root 'bin'
$fsrDir = Join-Path $binDir 'fsr'
$xessDir = Join-Path $binDir 'xess'
$d3dDir = Join-Path $binDir 'D3D12'
$tmpDir = Join-Path $env:TEMP 'zone_runtimes_dl'

New-Item -ItemType Directory -Path $fsrDir, $xessDir, $d3dDir, $tmpDir -Force | Out-Null
Add-Type -AssemblyName System.IO.Compression.FileSystem

Write-Host '============================================================'
Write-Host '  ZONE - Download Oficial de Runtimes (FSR / XeSS / D3D12)'
Write-Host '============================================================'
Write-Host ''

function Download-File($url, $dest) {
    Write-Host "Baixando: $(Split-Path $dest -Leaf) ..."
    $wc = New-Object System.Net.WebClient
    $wc.Headers.Add('User-Agent', 'zone-runtime-downloader')
    $wc.DownloadFile($url, $dest)
}

# 1. AMD FidelityFX FSR (GPUOpen official signedbin)
$fsrBase = 'https://raw.githubusercontent.com/GPUOpen-LibrariesAndSDKs/FidelityFX-SDK/main/Kits/FidelityFX/signedbin'
foreach ($dll in @('amd_fidelityfx_loader_dx12.dll', 'amd_fidelityfx_upscaler_dx12.dll', 'amd_fidelityfx_framegeneration_dx12.dll')) {
    $dst = Join-Path $fsrDir $dll
    if (-not (Test-Path -LiteralPath $dst)) {
        Download-File "$fsrBase/$dll" $dst
    } else {
        Write-Host "[OK] Ja existe: bin\fsr\$dll"
    }
}

# 2. Intel XeSS + XeSS FG (Intel official v3.0.2 SDK)
$xessNeeded = @('libxess.dll', 'libxess_fg.dll', 'libxell.dll')
$missingXess = $xessNeeded | Where-Object { -not (Test-Path -LiteralPath (Join-Path $xessDir $_)) }
if ($missingXess.Count -gt 0) {
    $xessZip = Join-Path $tmpDir 'XeSS_SDK_3.0.2.zip'
    Download-File 'https://github.com/intel/xess/releases/download/v3.0.2/XeSS_SDK_3.0.2.zip' $xessZip
    Write-Host 'Extraindo DLLs do Intel XeSS...'
    $zip = [System.IO.Compression.ZipFile]::OpenRead($xessZip)
    try {
        foreach ($entry in $zip.Entries) {
            $name = [System.IO.Path]::GetFileName($entry.FullName)
            if ($xessNeeded -contains $name) {
                $dst = Join-Path $xessDir $name
                if (-not (Test-Path -LiteralPath $dst)) {
                    [System.IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $dst, $true)
                    Write-Host "[OK] Extraido: bin\xess\$name"
                }
            }
        }
    } finally {
        $zip.Dispose()
    }
} else {
    Write-Host '[OK] DLLs do Intel XeSS ja existem em bin\xess\'
}

# 3. Microsoft D3D12 Agility SDK 1.620.2 (NuGet official)
$d3dNeeded = @('D3D12Core.dll', 'd3d12SDKLayers.dll')
$missingD3d = $d3dNeeded | Where-Object { -not (Test-Path -LiteralPath (Join-Path $d3dDir $_)) }
if ($missingD3d.Count -gt 0) {
    $d3dPkg = Join-Path $tmpDir 'd3d12_1.620.2.zip'
    Download-File 'https://api.nuget.org/v3-flatcontainer/microsoft.direct3d.d3d12/1.620.2/microsoft.direct3d.d3d12.1.620.2.nupkg' $d3dPkg
    Write-Host 'Extraindo D3D12 Agility SDK...'
    $zip = [System.IO.Compression.ZipFile]::OpenRead($d3dPkg)
    try {
        foreach ($entry in $zip.Entries) {
            if ($entry.FullName -match 'build/native/bin/x64/(D3D12Core\.dll|d3d12SDKLayers\.dll)$') {
                $name = [System.IO.Path]::GetFileName($entry.FullName)
                $dst = Join-Path $d3dDir $name
                [System.IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $dst, $true)
                Write-Host "[OK] Extraido: bin\D3D12\$name"
            }
        }
    } finally {
        $zip.Dispose()
    }
} else {
    Write-Host '[OK] DLLs do D3D12 Agility SDK ja existem em bin\D3D12\'
}

Remove-Item -LiteralPath $tmpDir -Recurse -Force -ErrorAction SilentlyContinue
Write-Host ''
Write-Host '[CONCLUIDO] Todos os runtimes (FSR, XeSS FG e D3D12) estao prontos!' -ForegroundColor Green
