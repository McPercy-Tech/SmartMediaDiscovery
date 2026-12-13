# Teststatus – Smart Media Discovery 7.0.0.12 / SMD Setup 0.4.1

## Versionsstand

- Produkt-, Paket-, Plugin-Assembly-, File- und InformationalVersion: `7.0.0.12`.
- Setup-interne Version: `0.4.1` (unverändert).
- Gateway-Version: `0.9.0` (unverändert).
- Channel-DataVersion: `87`; Artwork-URL-Revision: `611`; ImageEnhancer-Cachekennung: `v22`.
- Metadatenmarker: Filmquellen `v48`; MDBList-Film `v4`; MDBList-Serie `metadata-refresh-mdblist-series-v3`; Wikidata-Film `metadata-refresh-wikidata-v1`.

## Übernahmeumfang

- Der Branch enthält den für SMD 7.0.0.12 vorgesehenen Plugin- und Paketquellstand.
- Die Produkt-, Paket-, Assembly- und zugehörigen Dokumentationsangaben sind auf 7.0.0.12 ausgerichtet.

## Vorbereitete Änderungen

- Produkt-/Paket-/Assemblyversion zentral auf 7.0.0.12 ausgerichtet.
- Statusbanner für Wikidata-Filme auch ohne echtes Poster über eine transparente Statusfläche.
- Vorhandene Emby-Primary-Bilder haben Vorrang; die transparente Fläche wird nicht als Filmcover gewertet.
- Gezielter Metadata-FullRefresh und – nur bei posterlosen Wikidata-Filmen – Image-FullRefresh.
- Gemeinsame, zentrale Regressionstestdatei `Test-SMD.ps1` mit optionalem Build- und Live-Prüfmodus.
- Channel-DataVersion, Artwork-Revision und ImageEnhancer-Cachekennung für die betroffenen Änderungen angehoben.

## Noch auszuführende Prüfungen

- Windows PowerShell 5.1: vollständigen Lauf `01_Test.bat` / `Test-SMD.ps1 -Build` einschließlich Regressionen, Build- und Paginierungstestprojekt ausführen.
- Die aktualisierten Artefakte `Release/SMD-Package.zip` und `SMD-Setup.exe` auf Produkt-/Assemblyversion 7.0.0.12, Setup-Version 0.4.1, Manifest und SHA-256-Prüfsummen prüfen.
- Paketvalidierung einschließlich Manifest und SHA-256-Prüfungen.
- Installation/Aktualisierung auf dem Emby-Zielsystem.
- Emby-Laufzeitprüfung der posterlosen Statusbanner, echter Cover und der Listen unter „Sonstige Listen“.
- Sichtkontrolle auf Web- und TV-Clients.

## Artefaktstatus

Die Dateien `Release/SMD-Package.zip` und `SMD-Setup.exe` wurden im Build-Commit von `Bench-7.0.0.12` aktualisiert und mit identischen Dateiinhalten nach `main` übernommen. Ihre Inhalte und Versionsangaben müssen vor der Freigabe noch anhand der Paket-/Setup-Prüfung bestätigt werden.

**Status:** Quellstand und aktualisierte Build-Artefakte für 7.0.0.12 sind vorhanden. Regressionstest, abschließende Artefaktprüfung, Installation und Emby-Live-Abnahme sind noch offen.
