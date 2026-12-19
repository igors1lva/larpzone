@echo off
setlocal EnableExtensions EnableDelayedExpansion
title ZONE - Build Release (x86-64-v3)

set "ROOT=%~dp0"
if "%ROOT:~-1%"=="\" set "ROOT=%ROOT:~0,-1%"
cd /d "%ROOT%"

echo ============================================================
echo   ZONE - Compilacao Release (Windows x64 / x86-64-v3)
echo ============================================================
echo.

set "PATH=%USERPROFILE%\.cargo\bin;C:\Program Files\LLVM\bin;%PATH%"
set "XWIN=%USERPROFILE%\.xwin"
if not defined DXC if exist "%ROOT%\tools\dxc\dxc.exe" set "DXC=%ROOT%\tools\dxc\dxc.exe"

where cargo >nul 2>&1
if errorlevel 1 (
    echo [ERRO] cargo nao encontrado no PATH. Instale o Rust via rustup.
    pause
    exit /b 1
)

if exist "%XWIN%\crt\lib\x86_64" (
    echo [BUILD] Usando toolchain clang-cl + lld-link + xwin (%XWIN%)...
    set "CC=clang-cl"
    set "CXX=clang-cl"
    set "LIB=%XWIN%\crt\lib\x86_64;%XWIN%\sdk\lib\um\x86_64;%XWIN%\sdk\lib\ucrt\x86_64"
    for /d %%D in ("C:\Program Files\LLVM\lib\clang\*") do set "LIB=!LIB!;%%D\lib\windows"
    set "INCLUDE=%XWIN%\crt\include;%XWIN%\sdk\include\ucrt;%XWIN%\sdk\include\um;%XWIN%\sdk\include\shared"
    set "RUSTFLAGS=-C linker-flavor=lld-link -C target-cpu=x86-64-v3 -Lnative=%XWIN%\crt\lib\x86_64 -Lnative=%XWIN%\sdk\lib\um\x86_64 -Lnative=%XWIN%\sdk\lib\ucrt\x86_64"
) else (
    echo [BUILD] xwin nao encontrado em %XWIN%; usando toolchain padrao do sistema...
    set "RUSTFLAGS=-C target-cpu=x86-64-v3"
)

cargo build --release -p larp
if errorlevel 1 (
    echo.
    echo [ERRO] Falha na compilacao.
    pause
    exit /b 1
)

if not exist "%ROOT%\release\bin" mkdir "%ROOT%\release\bin"
copy /y "%ROOT%\target\release\larp.exe" "%ROOT%\release\bin\larp.exe" >nul
if exist "%ROOT%\target\shader-replace" xcopy /e /i /y "%ROOT%\target\shader-replace" "%ROOT%\release\bin\shader-replace" >nul
where dotnet >nul 2>&1
if not errorlevel 1 (
    dotnet publish "%ROOT%\launcher\ZoneLauncher.csproj" -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -o "%ROOT%\release" >nul
    if exist "%ROOT%\release\ZONE_Launcher.pdb" del /q "%ROOT%\release\ZONE_Launcher.pdb" >nul
)
if exist "%ROOT%\presets\rx6600-r55500\user.env" copy /y "%ROOT%\presets\rx6600-r55500\user.env" "%ROOT%\release\user.env" >nul
if exist "%ROOT%\presets\rx6600-r55500\options.ini" copy /y "%ROOT%\presets\rx6600-r55500\options.ini" "%ROOT%\release\options.ini" >nul
if exist "%ROOT%\presets\rx6600-r55500\data\7952987A\settings.ini" (
    if not exist "%ROOT%\release\data\7952987A" mkdir "%ROOT%\release\data\7952987A"
    copy /y "%ROOT%\presets\rx6600-r55500\data\7952987A\settings.ini" "%ROOT%\release\data\7952987A\settings.ini" >nul
)

echo.
echo [OK] Build concluida em: %ROOT%\release\bin\larp.exe
echo [OK] Para iniciar, abra o ZONE_Launcher.exe na pasta release\
pause
exit /b 0
