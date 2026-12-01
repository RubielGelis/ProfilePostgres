@echo off
setlocal
chcp 65001 >nul

cd /d "%~dp0"

set "PROJECT=ProfilePostgres.csproj"
set "CONFIG=%~1"
if "%CONFIG%"=="" set "CONFIG=Debug"

echo ==================================================
echo   Compilando y ejecutando ProfilePostgres (%CONFIG%)
echo ==================================================
echo.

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
    echo [ERROR] No se encontro el SDK de .NET ^(dotnet^) en el PATH ni en las rutas estandar.
    echo Instala .NET 8 SDK desde https://dotnet.microsoft.com/download
    echo.
    pause
    exit /b 1
)

if not exist "%PROJECT%" (
    echo [ERROR] No se encontro el archivo del proyecto: %PROJECT%
    echo.
    pause
    exit /b 1
)

echo [1/2] Compilando el proyecto...
"%DOTNET_CMD%" build "%PROJECT%" -c "%CONFIG%"
if errorlevel 1 (
    echo.
    echo [ERROR] La compilacion fallo. Revisa los errores anteriores.
    echo.
    pause
    exit /b 1
)

echo.
echo [2/2] Ejecutando ProfilePostgres...
"%DOTNET_CMD%" run --project "%PROJECT%" -c "%CONFIG%" --no-build
if errorlevel 1 (
    echo.
    echo [ERROR] La aplicacion termino con errores.
    echo.
    pause
    exit /b 1
)

endlocal
exit /b 0
