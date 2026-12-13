@echo off
setlocal
cd /d "%~dp0"

echo.
echo ==================================================
echo  Smart Media Discovery - Release, Setup und Install
echo ==================================================
echo.
echo Emby Server wird vor der Installation automatisch beendet.
echo Die Schritte werden in dieser Reihenfolge ausgefuehrt:
echo   1. Release-Paket erstellen (Release\SMD-Package.zip)
echo   2. Setup erstellen (SMD-Setup.exe im Hauptverzeichnis)
echo   3. Entwicklungsbuild direkt in Emby installieren
echo   4. EmbyServer.exe automatisch starten
echo.
echo Bei einem Fehler wird sofort abgebrochen.
echo.

call :RunStep "Release-Paket erstellen" "Build-ReleasePackage.ps1"
if errorlevel 1 goto :failed

call :RunStep "Setup-EXE erstellen" "Build-Setup.ps1"
if errorlevel 1 goto :failed

echo.
echo [STOP] Emby Server fuer die Installation beenden
taskkill /IM EmbyServer.exe /T /F >nul 2>&1
timeout /t 2 /nobreak >nul
tasklist /FI "IMAGENAME eq EmbyServer.exe" 2>nul | find /I "EmbyServer.exe" >nul
if not errorlevel 1 (
    set "RESULT=1"
    echo [FEHLER] EmbyServer.exe laeuft noch und konnte nicht beendet werden.
    goto :failed
)
echo [OK] Emby Server ist beendet.

call :RunStep "Entwicklungsbuild installieren" "Build-And-Install.ps1"
if errorlevel 1 goto :failed

echo.
echo [START] Emby Server starten
start "" "%APPDATA%\Emby-Server\system\EmbyServer.exe"
set "RESULT=%ERRORLEVEL%"
if not "%RESULT%"=="0" goto :failed
echo [OK] EmbyServer.exe wurde gestartet.

echo.
echo ==================================================
echo  Alle Schritte erfolgreich abgeschlossen.
echo.
echo  Release-Paket: Release\SMD-Package.zip
echo  Setup:         SMD-Setup.exe
echo  Emby:          Entwicklungsbuild installiert; EmbyServer.exe gestartet
echo.
echo  Emby Server wurde wieder gestartet.
echo ==================================================
pause
exit /b 0

:RunStep
echo.
echo [START] %~1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0%~2"
set "STEP_EXIT=%ERRORLEVEL%"
if not "%STEP_EXIT%"=="0" (
    echo.
    set "RESULT=%STEP_EXIT%"
    echo [FEHLER] %~1 fehlgeschlagen. Exitcode: %STEP_EXIT%
    exit /b %STEP_EXIT%
)
echo [OK] %~1
exit /b 0

:failed
echo.
echo ==================================================
echo  Ablauf abgebrochen. Exitcode: %RESULT%
echo  Bitte die Fehlermeldung des letzten Schritts pruefen.
echo ==================================================
pause
exit /b %RESULT%
