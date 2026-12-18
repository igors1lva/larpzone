<# :
@echo off
setlocal
title ZONE - Configurar Caminho do Jogo e Runtimes
set "ROOT=%~dp0"
if "%ROOT:~-1%"=="\" set "ROOT=%ROOT:~0,-1%"
powershell -NoProfile -ExecutionPolicy Bypass -Command "Invoke-Expression (([System.IO.File]::ReadAllText('%~f0') -split ('#__PS_' + 'CODE__'), 2)[1])"
pause
exit /b %ERRORLEVEL%
#>
#__PS_CODE__

$ErrorActionPreference = 'Stop'
$root = $env:ROOT
$envFile = Join-Path $root 'user.env'

Write-Host '============================================================'
Write-Host '  ZONE - Configuracao Inicial (Xbox Series S)'
Write-Host '============================================================'
Write-Host ''
Write-Host 'Cole o caminho completo da pasta do seu jogo (onde fica game_scarlett_master.exe) e aperte ENTER.'
Write-Host 'Exemplo: D:\Games\GTA6_SeriesS'
Write-Host ''

while ($true) {
    $dir = Read-Host 'Caminho do jogo'
    if ([string]::IsNullOrWhiteSpace($dir)) {
        Write-Host '[ERRO] Caminho vazio. Tente novamente.' -ForegroundColor Red
        continue
    }
    $dir = $dir.Trim().Trim('"').TrimEnd('\', '/')
    if (-not (Test-Path -LiteralPath $dir -PathType Container)) {
        Write-Host "[ERRO] Pasta nao encontrada: $dir" -ForegroundColor Red
        continue
    }
    if (-not (Test-Path -LiteralPath (Join-Path $dir 'game_scarlett_master.exe') -PathType Leaf)) {
        Write-Host "[AVISO] game_scarlett_master.exe nao encontrado em: $dir" -ForegroundColor Yellow
        $ans = Read-Host 'Salvar mesmo assim? (Y/N)'
        if ($ans -notmatch '^[YySs]') { continue }
    }
    break
}

$cacheDir = Join-Path $root 'cache'
$dataDir = Join-Path $root 'data'
New-Item -ItemType Directory -Path $cacheDir, $dataDir -Force | Out-Null

if (Test-Path -LiteralPath $envFile) {
    $lines = @(Get-Content -LiteralPath $envFile | Where-Object { $_ -notmatch '^(LARP_GAME_DIR|LARP_CACHE_DIR|LARP_DATA_DIR)=' })
} else {
    $lines = @(
        '# ZONE Preset: AMD Radeon RX 6600 (8 GB RDNA2) + Ryzen 5 5500 (6c/12t) + 32 GB RAM',
        'LARP_KEPT_MIPS_MB=128',
        'LARP_DSTORAGE_WORKERS=3',
        'LARP_PRELOAD_THREADS=2',
        'LARP_KEEP_SRV_LAYOUT=1',
        'LARP_MIP_BIAS=-0.25',
        'LARP_JOIN_WAKE=1',
        'LARP_WAIT_SPIN_US=10',
        'LARP_OPT_RECORD_PRIORITY=1',
        'LARP_SUBMIT_AHEAD=1',
        'LARP_HOST_FLOAT=5',
        'LARP_XESS_FG=2'
    )
}

$lines += "LARP_GAME_DIR=$dir"
$lines += "LARP_CACHE_DIR=$cacheDir"
$lines += "LARP_DATA_DIR=$dataDir"

[System.IO.File]::WriteAllLines($envFile, $lines, [System.Text.UTF8Encoding]::new($false))

Write-Host ''
Write-Host "[OK] Configuracao salva em: $envFile" -ForegroundColor Green
Write-Host "  LARP_GAME_DIR  = $dir"
Write-Host "  LARP_CACHE_DIR = $cacheDir"
Write-Host "  LARP_DATA_DIR  = $dataDir"
Write-Host ''

# Verificar runtimes em bin\
$binDir = Join-Path $root 'bin'
$fsrDir = Join-Path $binDir 'fsr'
$xessDir = Join-Path $binDir 'xess'
$d3dDir = Join-Path $binDir 'D3D12'

$fsrDlls = @('amd_fidelityfx_loader_dx12.dll', 'amd_fidelityfx_upscaler_dx12.dll', 'amd_fidelityfx_framegeneration_dx12.dll')
$xessDlls = @('libxess.dll', 'libxess_fg.dll', 'libxell.dll')
$d3dDlls = @('D3D12Core.dll', 'd3d12SDKLayers.dll')

$missingFsr = @($fsrDlls | Where-Object { -not (Test-Path -LiteralPath (Join-Path $fsrDir $_)) })
$missingXess = @($xessDlls | Where-Object { -not (Test-Path -LiteralPath (Join-Path $xessDir $_)) })
$missingD3d = @($d3dDlls | Where-Object { -not (Test-Path -LiteralPath (Join-Path $d3dDir $_)) })

if ($missingFsr.Count -gt 0 -or $missingXess.Count -gt 0 -or $missingD3d.Count -gt 0) {
    Write-Host '[AVISO] Algumas DLLs de runtime nao foram encontradas em bin\:' -ForegroundColor Yellow
    if ($missingFsr.Count -gt 0)  { Write-Host "  - FSR:   $($missingFsr -join ', ')" }
    if ($missingXess.Count -gt 0) { Write-Host "  - XeSS:  $($missingXess -join ', ')" }
    if ($missingD3d.Count -gt 0)  { Write-Host "  - D3D12: $($missingD3d -join ', ')" }
    Write-Host ''
    $dl = Read-Host 'Deseja baixar os runtimes oficiais faltantes agora? (Y/N)'
    if ($dl -match '^[YySs]') {
        $tmpDir = Join-Path $env:TEMP 'zone_runtimes_dl'
        New-Item -ItemType Directory -Path $fsrDir, $xessDir, $d3dDir, $tmpDir -Force | Out-Null
        Add-Type -AssemblyName System.IO.Compression.FileSystem

        function Download-RuntimeFile($url, $dest) {
            Write-Host "Baixando: $(Split-Path $dest -Leaf) ..."
            $wc = New-Object System.Net.WebClient
            $wc.Headers.Add('User-Agent', 'zone-runtime-downloader')
            $wc.DownloadFile($url, $dest)
        }

        if ($missingFsr.Count -gt 0) {
            $fsrBase = 'https://raw.githubusercontent.com/GPUOpen-LibrariesAndSDKs/FidelityFX-SDK/main/Kits/FidelityFX/signedbin'
            foreach ($dll in $missingFsr) {
                Download-RuntimeFile "$fsrBase/$dll" (Join-Path $fsrDir $dll)
                Write-Host "[OK] Baixado: bin\fsr\$dll"
            }
        }

        if ($missingXess.Count -gt 0) {
            $xessZip = Join-Path $tmpDir 'XeSS_SDK_3.0.2.zip'
            Download-RuntimeFile 'https://github.com/intel/xess/releases/download/v3.0.2/XeSS_SDK_3.0.2.zip' $xessZip
            Write-Host 'Extraindo DLLs do Intel XeSS...'
            $zip = [System.IO.Compression.ZipFile]::OpenRead($xessZip)
            try {
                foreach ($entry in $zip.Entries) {
                    $name = [System.IO.Path]::GetFileName($entry.FullName)
                    if ($missingXess -contains $name) {
                        $dst = Join-Path $xessDir $name
                        [System.IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $dst, $true)
                        Write-Host "[OK] Extraido: bin\xess\$name"
                    }
                }
            } finally {
                $zip.Dispose()
            }
        }

        if ($missingD3d.Count -gt 0) {
            $d3dPkg = Join-Path $tmpDir 'd3d12_1.620.2.zip'
            Download-RuntimeFile 'https://api.nuget.org/v3-flatcontainer/microsoft.direct3d.d3d12/1.620.2/microsoft.direct3d.d3d12.1.620.2.nupkg' $d3dPkg
            Write-Host 'Extraindo D3D12 Agility SDK...'
            $zip = [System.IO.Compression.ZipFile]::OpenRead($d3dPkg)
            try {
                foreach ($entry in $zip.Entries) {
                    if ($entry.FullName -match 'build/native/bin/x64/(D3D12Core\.dll|d3d12SDKLayers\.dll)$') {
                        $name = [System.IO.Path]::GetFileName($entry.FullName)
                        if ($missingD3d -contains $name) {
                            $dst = Join-Path $d3dDir $name
                            [System.IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $dst, $true)
                            Write-Host "[OK] Extraido: bin\D3D12\$name"
                        }
                    }
                }
            } finally {
                $zip.Dispose()
            }
        }

        Remove-Item -LiteralPath $tmpDir -Recurse -Force -ErrorAction SilentlyContinue
        Write-Host '[CONCLUIDO] Runtimes instalados com sucesso!' -ForegroundColor Green
    } else {
        Write-Host '[AVISO] Download ignorado. Sem FSR/XeSS em bin\, o jogo rodara no upscaler nativo.' -ForegroundColor Yellow
    }
} else {
    Write-Host '[OK] Todos os runtimes (FSR, XeSS FG e D3D12) ja estao instalados em bin\.' -ForegroundColor Green
}

Write-Host ''
Write-Host 'Agora voce ja pode abrir o jogo usando ZONE_LAUNCHER.cmd!'
