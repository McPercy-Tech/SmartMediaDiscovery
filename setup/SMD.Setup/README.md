# SMD Setup – Entwicklungsstand 0.1

Dieses Projekt ist die eigenständige Windows-x64-Setup-Anwendung für Smart Media Discovery. Es ist absichtlich vom SMD-Plugin- und Gateway-Quellcode getrennt.

## Ziel

- Veröffentlichung als einzelnes, Self-contained `SMD-Setup.exe`
- keine .NET-Runtime, kein .NET SDK und kein PowerShell auf dem Anwender-PC
- SMD-Dateien werden ausschließlich aus `SMD-Package.zip` neben der EXE bezogen
- das Paket wird mit Manifest, Dateigrößen und SHA-256-Prüfsummen geprüft

## Build

Auf einem Windows-x64-Entwicklungsrechner mit .NET SDK 10 oder neuer aus dem Projekt-Root:

```powershell
Set-ExecutionPolicy -Scope Process Bypass -Force; .\Build-Setup.ps1
```

Das Skript veröffentlicht diese Anwendung Self-contained als Einzeldatei.

## Funktionsumfang in 0.1

Die Oberfläche und die Paketprüfung sind implementiert. Die Installations-, Update-, Reparatur- und Deinstallationsaktionen sind noch nicht freigegeben. Die vorhandenen und auf dem Zielsystem getesteten `Build-And-Install.ps1`-/`Uninstall.ps1`-Abläufe bleiben bis zur vollständigen Portierung die Referenz.
