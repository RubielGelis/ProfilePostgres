@echo off
setlocal
chcp 65001 >nul

cd /d "%~dp0"

set "PROJECT=ProfilePostgres.csproj"
set "ISS_SCRIPT=installer\ProfilePostgres.iss"
set "PUBLISH_DIR=publish\win-x64"
set "DIST_DIR=dist"
set "OUTPUT_EXE=%DIST_DIR%\instaladorprofilepostgres.exe"
set "APP_VERSION=1.0.0"
set "SELF_CONTAINED=true"

if /I "%~1"=="--framework-dependent" set "SELF_CONTAINED=false"

echo ========================================================
echo   Generador de Instalador - ProfilePostgres (Inno Setup 6)
echo ========================================================
echo.

REM --- 1. Localizar dotnet.exe ---
set "DOTNET_CMD="
where dotnet >nul 2>&1
if not errorlevel 1 (
    set "DOTNET_CMD=dotnet"
) else if exist "%LOCALAPPDATA%\Microsoft\dotnet\dotnet.exe" (
    set "DOTNET_ROOT=%LOCALAPPDATA%\Microsoft\dotnet"
    set "PATH=%LOCALAPPDATA%\Microsoft\dotnet;%PATH%"
    set "DOTNET_CMD=%LOCALAPPDATA%\Microsoft\dotnet\dotnet.exe"
) else if exist "%ProgramFiles%\dotnet\dotnet.exe" (
    set "DOTNET_ROOT=%ProgramFiles%\dotnet"
    set "PATH=%ProgramFiles%\dotnet;%PATH%"
    set "DOTNET_CMD=%ProgramFiles%\dotnet\dotnet.exe"
) else if exist "%ProgramFiles(x86)%\dotnet\dotnet.exe" (
    set "DOTNET_ROOT=%ProgramFiles(x86)%\dotnet"
    set "PATH=%ProgramFiles(x86)%\dotnet;%PATH%"
    set "DOTNET_CMD=%ProgramFiles(x86)%\dotnet\dotnet.exe"
) else if exist "%USERPROFILE%\.dotnet\dotnet.exe" (
    set "DOTNET_ROOT=%USERPROFILE%\.dotnet"
    set "PATH=%USERPROFILE%\.dotnet;%PATH%"
    set "DOTNET_CMD=%USERPROFILE%\.dotnet\dotnet.exe"
)

if "%DOTNET_CMD%"=="" (
    echo [ERROR] No se encontro el SDK de .NET ^(dotnet^) en el PATH ni en rutas estandar.
    echo.
    pause
    exit /b 1
)

REM --- 2. Localizar ISCC.exe (Inno Setup 6) ---
set "ISCC_CMD="
where ISCC >nul 2>&1
if not errorlevel 1 (
    set "ISCC_CMD=ISCC"
) else if exist "%LOCALAPPDATA%\Programs\Inno Setup 6\ISCC.exe" (
    set "ISCC_CMD=%LOCALAPPDATA%\Programs\Inno Setup 6\ISCC.exe"
) else if exist "%ProgramFiles(x86)%\Inno Setup 6\ISCC.exe" (
    set "ISCC_CMD=%ProgramFiles(x86)%\Inno Setup 6\ISCC.exe"
) else if exist "%ProgramFiles%\Inno Setup 6\ISCC.exe" (
    set "ISCC_CMD=%ProgramFiles%\Inno Setup 6\ISCC.exe"
)

if "%ISCC_CMD%"=="" (
    echo [ERROR] No se encontro Inno Setup 6 ^(ISCC.exe^).
    echo Instala Inno Setup 6 desde https://jrsoftware.org/isinfo.php
    echo.
    pause
    exit /b 1
)

if not exist "%PROJECT%" (
    echo [ERROR] No se encontro el proyecto: %PROJECT%
    echo.
    pause
    exit /b 1
)

if not exist "%ISS_SCRIPT%" (
    echo [ERROR] No se encontro el script de Inno Setup: %ISS_SCRIPT%
    echo.
    pause
    exit /b 1
)

REM --- 3. Limpiar carpeta de publicacion anterior ---
if exist "%PUBLISH_DIR%" (
    echo [1/3] Limpiando publicacion anterior...
    rmdir /s /q "%PUBLISH_DIR%"
)

if not exist "%DIST_DIR%" mkdir "%DIST_DIR%"

REM --- 4. Publicar proyecto en Release (win-x64) ---
echo [2/3] Publicando ProfilePostgres ^(Release, win-x64, self-contained=%SELF_CONTAINED%^)...
"%DOTNET_CMD%" publish "%PROJECT%" -c Release -r win-x64 --self-contained %SELF_CONTAINED% -o "%PUBLISH_DIR%" -p:DebugType=none -p:DebugSymbols=false
if errorlevel 1 (
    echo.
    echo [ERROR] Fallo la publicacion de .NET. Revisa los errores anteriores.
    echo.
    pause
    exit /b 1
)

REM --- 5. Compilar instalador con Inno Setup 6 ---
echo.
echo [3/3] Generando instalador con Inno Setup 6...
"%ISCC_CMD%" /DAppVersion="%APP_VERSION%" /DPublishDir="..\%PUBLISH_DIR%" /DOutputDirPath="..\%DIST_DIR%" "%ISS_SCRIPT%"
if errorlevel 1 (
    echo.
    echo [ERROR] Fallo la compilacion del instalador con Inno Setup 6.
    echo.
    pause
    exit /b 1
)

echo.
echo ========================================================
if exist "%OUTPUT_EXE%" (
    echo [OK] Instalador generado correctamente:
    echo      %~dp0%OUTPUT_EXE%
) else (
    echo [ADVERTENCIA] Inno Setup termino sin errores, pero no se encontro %OUTPUT_EXE%.
)
echo ========================================================
echo.
pause
endlocal
exit /b 0
