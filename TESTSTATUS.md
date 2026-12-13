# Teststatus – Smart Media Discovery 7.0.0.12 / SMD Setup 0.4.1

## Versionsstand

- Technische Codebasis: interner Entwicklungsstand `0.0.0.23`, inhaltlich 1:1 übernommen.
- Gegenüber Entwicklungsstand 0.0.0.23 wurden keine zusätzlichen Funktionsänderungen vorgenommen; dieser Branch bildet denselben technischen Stand unter der Produktversion 7.0.0.12 ab.

- Produkt-, Paket-, Plugin-Assembly-, File- und InformationalVersion: `7.0.0.12`.
- Setup-interne Version: `0.4.1` (unverändert).
- Gateway-Version: `0.9.0` (unverändert).
- Channel-DataVersion: `87`; Artwork-URL-Revision: `611`; ImageEnhancer-Cachekennung: `v22`.
- Metadatenmarker: Filmquellen `v48`; MDBList-Film `v4`; MDBList-Serie `metadata-refresh-mdblist-series-v3`; Wikidata-Film `metadata-refresh-wikidata-v1`.

## Übernahmeumfang

- Funktionscode entspricht 1:1 dem internen Entwicklungsstand 0.0.0.23.
- Geändert wurden ausschließlich die Release-Versionierung und dazugehörige Versions-/Paket-/Dokumentationskennungen.

## Vorbereitete Änderungen

- Produkt-/Paket-/Assemblyversion zentral auf 7.0.0.12 ausgerichtet.
- Statusbanner für Wikidata-Filme auch ohne echtes Poster über eine transparente Statusfläche.
- Vorhandene Emby-Primary-Bilder haben Vorrang; die transparente Fläche wird nicht als Filmcover gewertet.
- Gezielter Metadata-FullRefresh und – nur bei posterlosen Wikidata-Filmen – Image-FullRefresh.
- Gemeinsame, zentrale Regressionstestdatei `Test-SMD.ps1` mit optionalem Build- und Live-Prüfmodus.
- Channel-DataVersion, Artwork-Revision und ImageEnhancer-Cachekennung für die betroffenen Änderungen angehoben.

## Noch auszuführende Prüfungen

- Windows PowerShell 5.1: `01_Test.bat` / `Test-SMD.ps1 -Build`.
- Erfolgreiche Kompilierung von Plugin, Gateway, Setup und Paginierungstestprojekt.
- Neuaufbau von `Release/SMD-Package.zip` und `SMD-Setup.exe`.
- Paketvalidierung einschließlich Manifest und SHA-256-Prüfungen.
- Installation/Aktualisierung auf dem Emby-Zielsystem.
- Emby-Laufzeitprüfung der posterlosen Statusbanner, echter Cover und der Listen unter „Sonstige Listen“.
- Sichtkontrolle auf Web- und TV-Clients.

## Artefaktstatus

Die im Bench vorhandenen `Release/SMD-Package.zip` und `SMD-Setup.exe` stammen aus einem älteren Stand. Sie sind keine geprüften 7.0.0.12-Artefakte und dürfen nicht als solche weitergegeben werden. Erst nach erfolgreichem Build und den oben genannten Prüfungen kann der Branch als freigabefähig gelten.

**Status:** Quellstand und Versionskennungen 7.0.0.12 sind vorbereitet. Build, Paket, Setup, Installation und Emby-Live-Abnahme sind noch offen.
