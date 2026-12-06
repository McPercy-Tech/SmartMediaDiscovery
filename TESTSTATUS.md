# Teststatus – Smart Media Discovery 7.0.0.5 / SMD Setup 0.4.1

## Aktueller Quellstand
- SMD Produkt-/Paket-/Plugin-Assemblyversion: **7.0.0.5**.
- Setup-interne Version: **0.4.1**.
- Windows x64; Emby Server 4.10.x.
- Cache-/Artwork-Kennungen unverändert: Channel-DataVersion 81, Artwork-URL-Revision 610, Metadatenmarker v48, ImageEnhancer-Cachekennung v20.

## Anlass für 7.0.0.5
Beim Update von SMD 7.0.0.4 meldete das Setup, dass die native `libSkiaSharp.dll` im Emby-ProgramData-Verzeichnis von einem anderen Prozess verwendet wird. Der Rollback versuchte anschließend dieselbe DLL zurückzuschreiben, weil das Mutationsflag bereits vor dem fehlgeschlagenen Kopierversuch gesetzt worden war.

7.0.0.5 adressiert beide Punkte:
- Gleich gebliebene SkiaSharp-2.88.9-Dateien werden per SHA-256 erkannt und nicht überschrieben.
- Abweichende Dateien werden vor jeder Sicherung oder Installation auf exklusive Ersetzbarkeit geprüft.
- Plugin- und Skia-Dateien werden zuerst in temporäre Dateien im Zielverzeichnis kopiert und danach atomar ersetzt.
- Mutationsflags werden erst nach erfolgreichem Austausch gesetzt.
- Rollback verwendet ebenfalls atomaren Dateiaustausch.
- Der direkte Entwickler-Build `Build-And-Install.ps1` verwendet dieselbe Schutzlogik.

## Prüfungen im Quellpaket
- `Test-SMDSetup.ps1`: prüft Setup-Dialoge, Portmigration, Dateisperren, atomaren Austausch und Rollback.
- `Verify-Package.ps1`: prüft Pflichtdateien, Versionen, Lizenzdateien und die DLL-Sperrlogik.
- `Test-SMD705.ps1`: statische Quelltext-/Integrationsprüfung einschließlich der neuen Updateabsicherung.
- `Test-SMD705-Endpoint.ps1`: Laufzeitprüfung der Gateway-Health und 20 Artwork-Endpunkte.

## Noch durch den Anwender auszuführen
1. `Test-SMDSetup.ps1`
2. `Verify-Package.ps1`
3. `Test-SMD705.ps1`
4. `Build-Setup.ps1`
5. `Build-ReleasePackage.ps1`
6. Setup-Update mit SMD 7.0.0.5 testen; danach Emby starten und `Test-SMD705-Endpoint.ps1` ausführen.

**Wichtig:** Dieses Quellpaket wurde hier strukturell und statisch geprüft. Ein Windows-.NET-Build oder ein echter Emby-Update-/Rollback-Laufzeittest wurde hier nicht ausgeführt. Eine Freigabe als finaler Release-Stand erfolgt erst nach diesen Windows-Tests.
