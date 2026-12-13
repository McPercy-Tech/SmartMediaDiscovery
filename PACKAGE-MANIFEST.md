# Paketmanifest – Smart Media Discovery 7.0.0.12

> **Technische Basis: interner Entwicklungsstand 0.0.0.23 – unverändert 1:1 übernommen.** SMD 7.0.0.12 ist die neue Produkt-/Releaseversion dieses identischen Funktionsstands. Es wurden bei der Übernahme keine zusätzlichen Funktionsänderungen vorgenommen; angepasst wurden Produkt-, Paket-, Assembly- und zugehörige Versions-/Dokumentationsangaben. Die in diesem Branch vorhandenen `Release/SMD-Package.zip` und `SMD-Setup.exe` sind ältere Binärartefakte und wurden nicht als 7.0.0.12 neu gebaut. Vor Installation oder Freigabe müssen Paket und Setup auf Basis dieses Quellstands neu erstellt und geprüft werden. Die Setup-interne Versionsnummer bleibt separat bei 0.4.1.

## Versions- und Laufzeitstand

- Technische Codebasis: interner Entwicklungsstand `0.0.0.23` (1:1, ohne funktionale Abweichung übernommen).

- Produktversion: `7.0.0.12`
- Paketversion: `7.0.0.12`
- Plugin-Assembly-, File- und InformationalVersion: `7.0.0.12`
- Setup-interne Version: `0.4.1` (eigenständige Windows-x64-Anwendung)
- Gateway: `SMD.SearchGateway 0.9.0`
- Channel-DataVersion: `87`
- Artwork-URL-Revision: `611`
- Metadatenmarker: `v48` für übrige Filmquellen; MDBList-Film `v4`; MDBList-Serie `metadata-refresh-mdblist-series-v3`; Wikidata-Film `metadata-refresh-wikidata-v1`
- ImageEnhancer-Cachekennung: `v22`
- Zielsystem: Emby Server 4.10.x unter Windows x64
- Buildvoraussetzung: .NET SDK 10 oder neuer

## Änderungen in 7.0.0.12

- Posterlose Wikidata-Filme können ein Statusbanner auf einer vollständig transparenten Bildfläche anzeigen.
- Das transparente Statuscanvas ist kein Ersatzcover. Sobald ein echtes Emby-Primary-Bild verfügbar ist, wird dieses mit dem vorhandenen Statusbanner verwendet.
- Für bereits gespeicherte Wikidata-Filmitems ohne P3383-/Emby-Poster wird ein gezielter Metadata-FullRefresh und zusätzlich ein Image-FullRefresh angefordert.
- Der Providerabschluss verlangt bei diesen Items eine gespeicherte Overview und ein echtes, nicht transparentes Primary-Bild.
- Die bestehenden Kindkacheln unter „Sonstige Listen“ behalten dynamische Eintrags-Cover und erhalten kein festes SMD-Artwork; die Elternkachel behält ihr Logo.

## Build- und Installationswege

- `Build-And-Install.ps1`: Plugin und Gateway direkt bauen und lokal installieren.
- `Build-ReleasePackage.ps1`: Plugin/Gateway bauen und `Release/SMD-Package.zip` mit Manifest und SHA-256-Prüfsummen erstellen.
- `Build-Setup.ps1`: eigenständige `SMD-Setup.exe` im Projekt-Hauptverzeichnis erstellen.
- `01_Test.bat`: zentralen Regressionstest mit Build und MDBList-Paginierungs-Laufzeittests starten; installiert nichts.
- `Test-SMD.ps1`: zentrale versionsneutrale Prüfung. Ohne Schalter read-only; mit `-Build` zusätzlich Kompilierung und Paginierungs-Laufzeittests; mit `-Live` optionale Prüfung eines laufenden Gateways.
- `02_Install.bat`: vorbereiteten Build-/Installationsablauf starten.

## Paketinhalt und Freigabegrenze

Das Release-Paket enthält den Plugin- und Gateway-Quellcode, Setup-Quellcode, eingebettete Artworks, Installations- und Deinstallationsskripte, Benutzeranleitungen, Regressionstestplan und Rechtstexte. Das ZIP enthält keine vorgebaute Plugin-DLL oder Gateway-EXE; diese werden beim Paketbau erzeugt.

Ein erfolgreicher statischer Quelltexttest ersetzt weder den Windows-Build noch Installation und Emby-Laufzeitprüfung. Vor einer Freigabe müssen `01_Test.bat`, Paket- und Setup-Build, Paketvalidierung, Installation und manuelle Emby-Abnahme erfolgreich sein.
