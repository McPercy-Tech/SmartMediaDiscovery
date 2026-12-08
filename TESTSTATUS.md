# Teststatus – Smart Media Discovery 7.0.0.11 / SMD Setup 0.4.1

- SMD Produkt-/Paket-/Plugin-Assemblyversion: 7.0.0.11.
- Setup-interne Version: 0.4.1 (unverändert; Paketversionsanzeige und Deinstallations-Fallback wurden auf 7.0.0.11 ausgerichtet).
- MDBList-Sprachmarker: v4.
- ImageEnhancer-Cachekennung: v21.
- Channel-DataVersion 81, Artwork-URL-Revision 610, MDBList-Metadatenmarker v2, Gateway 0.9.0 und Setup 0.4.1 bleiben unverändert.

## Änderungen in 7.0.0.11

- Behebt den Rückfall auf englische MDBList-Serienbeschreibungen nach einem Emby-Neustart mit automatischem Channel-Refresh.
- Der gemeinsame Sprach-Bridge-Pfad wartet vor jeder Markerentscheidung batchweise, bis Embys automatische Kanal-Metadatenläufe beendet sind.
- Danach wird das gespeicherte Emby-Kanalitem erneut aus der Datenbank geladen. Die Prüfung verwendet damit die tatsächlich aktuelle Overview und keinen möglicherweise veralteten In-Memory-Zustand.
- Sprachmarker speichern jetzt neben der bevorzugten Sprache einen SHA-256-Fingerprint der zuletzt lokalisierten Overview. Ein Eintrag wird nur übersprungen, wenn die gespeicherte Beschreibung inhaltlich weiterhin exakt dem markierten Text entspricht.
- Wird die deutsche Overview durch den MDBList-Fallback ersetzt, stimmt der Fingerprint nicht mehr. SMD plant den Emby-Sprachrefresh erneut ein.
- Der Markerordner wechselt von v3 auf v4. Vorhandene Marker werden dadurch einmalig ungültig und alle gespeicherten MDBList-Einträge durchlaufen die neue Prüfung.
- Normale MDBList-Serienlisten und Serien in gemischten Listen verwenden denselben Bridge-Pfad. Sonarr-Suchergebnisse bleiben ausgeschlossen.
- Der Batch-Wartepfad vermeidet eine serielle Wartezeit von drei Leerlaufprüfungen pro Item.

## GitHub-Regressionstest

`Test-SMD711.ps1` prüft:
- durchgängige Produkt-/Assembly-/Paketversion 7.0.0.11
- Sprachmarker v4 und SHA-256-Fingerprint der aktuellen Overview
- Reihenfolge: Emby-Refresh-Queue abwarten, gespeichertes Item neu laden, erst danach Marker prüfen
- automatische erneute Lokalisierung, wenn sich der gespeicherte Beschreibungstext seit dem letzten erfolgreichen Sprachrefresh geändert hat
- die bestehenden E-Badge-, MDBList-Nullwert-, Poster-/ID-Fallback- und Sprachrefresh-Regressionen aus 7.0.0.10/7.0.0.9

`Test-SMDSetup.ps1` prüft die unveränderte Setup-Version 0.4.1 sowie die Anzeige und den Deinstallations-Fallback für das SMD-Paket 7.0.0.11.

## Noch ausstehende Zielsystemtests

1. `Test-SMD711.ps1`, `Test-SMDSetup.ps1` und `Verify-Package.ps1` unter Windows PowerShell 5.1 ausführen.
2. Plugin-/Gateway-Paket mit `Build-ReleasePackage.ps1` und Setup-EXE mit `Build-Setup.ps1` bauen.
3. Das Paket über SMD Setup auf dem Emby-Zielsystem aktualisieren und die geladene Plugin-Assembly 7.0.0.11 kontrollieren.
4. Emby vollständig neu starten und den automatischen `RefreshInternetChannels`-Ablauf abwarten.
5. Danach mehrere reine Serienlisten und mehrere gemischte Listen prüfen. Serienbeschreibungen müssen weiterhin in der konfigurierten Emby-Metadatensprache angezeigt werden.
6. Den automatischen Sprachrefresh im Emby-Log kontrollieren: erst Queue-Leerlauf, dann Marker-/Fingerprint-Prüfung; bei überschriebenem Text muss ein erneuter gezielter Refresh starten.
7. Einen zweiten Emby-Neustart durchführen. Bereits lokalisierte Beschreibungen sollen bei unverändertem Text nicht unnötig erneut aktualisiert werden.
8. Film-Beschreibungen, Poster, Radarr-/Sonarr-Bestand, E-Badge-Farben und andere MDBList-Funktionen stichprobenartig auf unverändertes Verhalten prüfen.

Status: Quellcode, Versionsangaben und statische Regressionstests sind auf GitHub vorbereitet. Windows-Builds, Paket-Erstellung, Setup-Build, Update, Neustart-/Channel-Refresh-Laufzeittests und Emby-Abnahme sind noch nicht ausgeführt. Vorhandene Binärartefakte sind nicht automatisch auf 7.0.0.11 aktualisiert.
