@echo off
setlocal EnableExtensions EnableDelayedExpansion
title ZONE Launcher - Xbox Series S (RX 6600 / R5 5500)

set "ROOT=%~dp0"
if "%ROOT:~-1%"=="\" set "ROOT=%ROOT:~0,-1%"
set "EXE=%ROOT%\bin\larp.exe"
set "ENVFILE=%ROOT%\user.env"

echo ============================================================
echo   ZONE - Xbox Series S Compatibility Launcher
echo   Foco: RX 6600 8GB (RDNA2) + Ryzen 5 5500 + 32GB RAM
echo ============================================================
echo.

if not exist "%EXE%" (
    echo [ERRO] Executavel nao encontrado em:
    echo        %EXE%
    echo.
    echo Compile o projeto com BUILD_ZONE.cmd ou coloque larp.exe em bin\.
    pause
    exit /b 1
)

if exist "%ENVFILE%" (
    echo [ZONE] Carregando variaveis de %ENVFILE%...
    for /f "usebackq eol=# tokens=1,* delims==" %%A in ("%ENVFILE%") do (
        set "K=%%~A"
        set "V=%%~B"
        if not "!K!"=="" (
            set "!K!=!V!"
        )
    )
) else (
    echo [AVISO] user.env nao encontrado, aplicando padroes RX 6600 / R5 5500...
    set "LARP_KEPT_MIPS_MB=128"
    set "LARP_DSTORAGE_WORKERS=3"
    set "LARP_PRELOAD_THREADS=2"
    set "LARP_KEEP_SRV_LAYOUT=1"
    set "LARP_MIP_BIAS=-0.25"
    set "LARP_JOIN_WAKE=1"
    set "LARP_WAIT_SPIN_US=10"
    set "LARP_OPT_RECORD_PRIORITY=1"
    set "LARP_SUBMIT_AHEAD=1"
    set "LARP_XESS_FG=2"
)

set "BUDGET=2720"
if exist "%ROOT%\options.ini" (
    for /f "usebackq eol=; tokens=1,* delims==" %%A in ("%ROOT%\options.ini") do (
        for /f "tokens=* delims= " %%K in ("%%A") do set "OPT_K=%%K"
        for /f "tokens=* delims= " %%V in ("%%B") do set "OPT_V=%%V"
        if /i "!OPT_K!"=="stream_budget" set "BUDGET=!OPT_V!"
    )
)

if not defined LARP_GAME_DIR (
    echo [ERRO] Caminho do jogo nao configurado.
    echo        Execute configurar_arquivos.bat primeiro e cole a pasta do jogo.
    pause
    exit /b 1
)

if not exist "%LARP_GAME_DIR%\game_scarlett_master.exe" (
    echo [ERRO] game_scarlett_master.exe nao encontrado em:
    echo        "%LARP_GAME_DIR%"
    echo        Execute configurar_arquivos.bat novamente.
    pause
    exit /b 1
)

echo [ZONE] Iniciando modo Xbox Series S (stream_budget=%BUDGET% MB)...
echo.

cd /d "%ROOT%"
"%EXE%" run --console series-s --execute --stream-budget %BUDGET% "%LARP_GAME_DIR%\game_scarlett_master.exe" %*
set "CODE=%ERRORLEVEL%"

echo.
echo [ZONE] Processo finalizado com codigo: %CODE%
if not "%CODE%"=="0" (
    echo [DICA] Verifique logs\play.log e data\7952987A\crashes.log para detalhes.
    pause
)
exit /b %CODE%
