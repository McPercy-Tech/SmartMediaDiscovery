@echo off
setlocal
cd /d "%~dp0"

echo.
echo ============================================
echo  Smart Media Discovery - Entwicklerpruefung
echo ============================================
echo.
echo Die Pruefung kontrolliert Versionen, Paket, SMD-Funktionen,
echo Regressionen, kompiliert alle Projekte und fuehrt Laufzeittests aus.
echo.
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Test-SMD.ps1" -Build
set "RESULT=%ERRORLEVEL%"

echo.
if not "%RESULT%"=="0" goto :failed

echo ============================================
echo  Alle ausgefuehrten Pruefungen erfolgreich.
echo  Jetzt kann 02_Install.bat gestartet werden.
echo ============================================
pause
exit /b 0

:failed
echo ============================================
echo  Die Pruefung ist fehlgeschlagen. Exitcode: %RESULT%
echo  Build und Installation wurden NICHT gestartet.
echo ============================================
pause
exit /b %RESULT%
