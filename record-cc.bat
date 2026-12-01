@echo off
rem Records the game's traffic for N seconds (default 300) into captures\aion2_<date>.pcap
rem Usage: record-cc.bat [seconds]
setlocal
cd /d "%~dp0"
set SECS=%1
if "%SECS%"=="" set SECS=300
echo Recording for %SECS% seconds. Do NOT close this window: the file is complete only when it ends by itself.
src\AionMeter.Cli\bin\Release\net10.0\aionmeter-cli.exe live %SECS% --record
echo.
echo Done. The capture is in "%~dp0captures".
pause
