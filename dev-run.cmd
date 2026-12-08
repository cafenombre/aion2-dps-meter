@echo off
rem Closes the running meter, rebuilds it from the sources and starts the fresh build.
setlocal
cd /d "%~dp0"
taskkill /IM AION2DpsMeter.exe /F >nul 2>&1
rem The exe stays locked for a moment after the process ends.
"%SystemRoot%\System32\ping.exe" -n 2 127.0.0.1 >nul
dotnet build src\AionMeter.App -c Release -v q --nologo
if errorlevel 1 (
    echo.
    echo Build failed: the meter was not restarted.
    pause
    exit /b 1
)
start "" "src\AionMeter.App\bin\Release\net10.0-windows\AION2DpsMeter.exe"
