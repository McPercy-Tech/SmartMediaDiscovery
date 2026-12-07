# Teststatus – Smart Media Discovery 7.0.0.6 / SMD Setup 0.4.1

- SMD Produkt-/Paket-/Plugin-Assemblyversion: **7.0.0.6**.
- Setup-interne Version: **0.4.1** (unverändert; Setup-Code wurde nicht geändert).
- Zweck dieses Quellupdates: MDBList-Filmbeschreibungen sollen bereits beim ersten Laden der Film- und gemischten Listen in Emby erscheinen.
- Geänderte Pfade: `MDBListClient.cs`, `MDBListMixedClient.cs`, `SmartMediaDiscoveryChannel.cs` und `Build-And-Install.ps1`.
- Cache-/Artwork-Kennungen unverändert: Channel-DataVersion 81, Artwork-URL-Revision 610, Metadatenmarker v48, ImageEnhancer-Cachekennung v20.

## Inhaltliche Prüfung

- Normale MDBList-Filmlisten fragen `poster,description` an, deserialisieren `description` und verwenden `overview` als Rückfall.
- Gemischte MDBList-Listen verwenden `description` nun auch im Filmzweig; die Serienverarbeitung bleibt bestehen.
- Geänderte Seitencache-Kennungen verhindern die Wiederverwendung alter Ergebnisse ohne Filmbeschreibung.
- Diagnoseausgaben zählen die tatsächlich übernommenen Film-/Serienbeschreibungen.
- Der Datei-Austausch im direkten Installer folgt wieder der zuvor verwendeten `Copy-Item -Force`-Methode. Die geprüften Backup-, Hash- und Rollback-Schritte bleiben erhalten; die mit Windows PowerShell 5.1 inkompatible `File.Replace(..., $null, ...)`-Variante ist entfernt.

## Noch ausstehende Zielsystemtests

1. `Test-SMD706.ps1` unter Windows PowerShell 5.1 ausführen (einschließlich des PowerShell-5.1-kompatiblen Datei-Austauschs).
2. `Build-ReleasePackage.ps1` mit .NET SDK 10 oder neuer ausführen (oder `Build-And-Install.ps1` für den direkten Entwickler-Build und die lokale Installation verwenden).
3. SMD 7.0.0.6 in Emby installieren und normale MDBList-Filmlisten sowie gemischte Listen ohne manuellen Metadaten-Refresh prüfen.
4. Im Emby-Serverlog die Diagnosewerte `Filmbeschreibungen=` kontrollieren.

**Status:** GitHub-Quelländerungen vorbereitet und inhaltlich statisch geprüft. Hier wurde kein Windows-Build und kein Emby-Laufzeittest ausgeführt. Die vorhandenen Downloads `SMD-Package.zip` und `SMD-Setup.exe` bleiben bis zum erfolgreichen Zielsystemtest auf 7.0.0.5.
