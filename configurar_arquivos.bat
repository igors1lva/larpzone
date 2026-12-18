@echo off
setlocal EnableExtensions EnableDelayedExpansion
title ZONE - Configurar Caminho do Jogo

set "ROOT=%~dp0"
if "%ROOT:~-1%"=="\" set "ROOT=%ROOT:~0,-1%"
set "ENVFILE=%ROOT%\user.env"

echo ============================================================
echo   ZONE - Configuracao Inicial (Xbox Series S)
echo ============================================================
echo.
echo Cole abaixo o caminho completo da pasta do seu jogo
echo (a pasta que contem game_scarlett_master.exe) e aperte ENTER.
echo Exemplo: D:\Games\GTA6_SeriesS
echo.

:ASK_PATH
set "GAME_DIR="
set /p "GAME_DIR=Caminho do jogo: "

if not defined GAME_DIR (
    echo [ERRO] Nenhum caminho informado. Tente novamente.
    echo.
    goto ASK_PATH
)

:: Remove aspas caso o usuario use "Copiar como caminho" no Windows
set "GAME_DIR=%GAME_DIR:"=%"
if "%GAME_DIR:~-1%"=="\" set "GAME_DIR=%GAME_DIR:~0,-1%"

if not exist "%GAME_DIR%" (
    echo [ERRO] Pasta nao encontrada: "%GAME_DIR%"
    echo Verifique o caminho e tente novamente.
    echo.
    goto ASK_PATH
)

if not exist "%GAME_DIR%\game_scarlett_master.exe" (
    echo [AVISO] "game_scarlett_master.exe" nao foi encontrado dentro de:
    echo         "%GAME_DIR%"
    set /p "CONT=Deseja salvar mesmo assim? (S/N): "
    if /i not "!CONT!"=="S" (
        echo.
        goto ASK_PATH
    )
)

if not exist "%ROOT%\cache" mkdir "%ROOT%\cache"
if not exist "%ROOT%\data" mkdir "%ROOT%\data"

set "TMPENV=%ENVFILE%.tmp"
if exist "%TMPENV%" del /f /q "%TMPENV%"

if exist "%ENVFILE%" (
    for /f "usebackq delims=" %%L in ("%ENVFILE%") do (
        set "LINE=%%L"
        echo !LINE! | findstr /b /i "LARP_GAME_DIR=" >nul
        if errorlevel 1 (
            echo !LINE! | findstr /b /i "LARP_CACHE_DIR=" >nul
            if errorlevel 1 (
                echo !LINE! | findstr /b /i "LARP_DATA_DIR=" >nul
                if errorlevel 1 (
                    >>"%TMPENV%" echo !LINE!
                )
            )
        )
    )
) else (
    >>"%TMPENV%" echo # ZONE Preset: AMD Radeon RX 6600 (8 GB RDNA2) + Ryzen 5 5500 (6c/12t) + 32 GB RAM
    >>"%TMPENV%" echo LARP_KEPT_MIPS_MB=128
    >>"%TMPENV%" echo LARP_DSTORAGE_WORKERS=3
    >>"%TMPENV%" echo LARP_PRELOAD_THREADS=2
    >>"%TMPENV%" echo LARP_KEEP_SRV_LAYOUT=1
    >>"%TMPENV%" echo LARP_MIP_BIAS=-0.25
    >>"%TMPENV%" echo LARP_JOIN_WAKE=1
    >>"%TMPENV%" echo LARP_WAIT_SPIN_US=10
    >>"%TMPENV%" echo LARP_OPT_RECORD_PRIORITY=1
    >>"%TMPENV%" echo LARP_SUBMIT_AHEAD=1
    >>"%TMPENV%" echo LARP_HOST_FLOAT=5
    >>"%TMPENV%" echo LARP_XESS_FG=2
)

>>"%TMPENV%" echo LARP_GAME_DIR=%GAME_DIR%
>>"%TMPENV%" echo LARP_CACHE_DIR=%ROOT%\cache
>>"%TMPENV%" echo LARP_DATA_DIR=%ROOT%\data

move /y "%TMPENV%" "%ENVFILE%" >nul

echo.
echo [OK] Configuracao salva com sucesso em:
echo      %ENVFILE%
echo.
echo   LARP_GAME_DIR  = %GAME_DIR%
echo   LARP_CACHE_DIR = %ROOT%\cache
echo   LARP_DATA_DIR  = %ROOT%\data
echo.
echo Agora voce ja pode abrir o jogo usando ZONE_LAUNCHER.cmd!
pause
exit /b 0
