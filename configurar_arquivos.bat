<# :
@echo off
setlocal
title ZONE - Configurar Caminho do Jogo
set "ROOT=%~dp0"
if "%ROOT:~-1%"=="\" set "ROOT=%ROOT:~0,-1%"
powershell -NoProfile -ExecutionPolicy Bypass -Command "Invoke-Expression (([System.IO.File]::ReadAllText('%~f0') -split ('#__PS_' + 'CODE__'), 2)[1])"
pause
exit /b %ERRORLEVEL%
#>
#__PS_CODE__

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
        $ans = Read-Host 'Salvar mesmo assim? (S/N)'
        if ($ans -notmatch '^[Ss]') { continue }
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

$fsrOk = Test-Path -LiteralPath (Join-Path $root 'bin\fsr\amd_fidelityfx_loader_dx12.dll')
$xessOk = Test-Path -LiteralPath (Join-Path $root 'bin\xess\libxess_fg.dll')
$rtScript = Join-Path $root 'baixar_runtimes.bat'
if ((-not $fsrOk -or -not $xessOk) -and (Test-Path -LiteralPath $rtScript)) {
    Write-Host '[AVISO] DLLs do FSR ou Intel XeSS FG nao encontradas em bin\.' -ForegroundColor Yellow
    $dl = Read-Host 'Deseja baixar os runtimes oficiais (FSR + XeSS FG + D3D12) agora? (S/N)'
    if ($dl -match '^[Ss]') {
        & cmd.exe /c "`"$rtScript`" --nopause"
    }
}

Write-Host ''
Write-Host 'Agora voce ja pode abrir o jogo usando ZONE_LAUNCHER.cmd!'
