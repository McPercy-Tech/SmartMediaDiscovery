# Teststatus – Smart Media Discovery 7.0.0.10 / SMD Setup 0.4.1

- SMD Produkt-/Paket-/Plugin-Assemblyversion: 7.0.0.10.
- Setup-interne Version: 0.4.1 (unverändert; Setup-Code wurde nicht geändert).
- ImageEnhancer-Cachekennung: v21.
- Channel-DataVersion 81, Artwork-URL-Revision 610, MDBList-Metadatenmarker v2, MDBList-Sprachmarker v3 und Gateway 0.9.0 bleiben unverändert.

## Änderungen in 7.0.0.10

- Reines E wird anhand des Emby-Channel-Item-Typs eingefärbt: Film = Radarr-Orange, Serie = Sonarr-Hellblau. Die Bestands- und Trefferermittlung ist nicht geändert.
- Die Cachekennung v21 erzwingt die Neuerstellung der Statusbilder mit der korrigierten E-Farbe.
- Das MDBList-Serien-Datenmodell behandelt id, release_year und year als nullable Zahlenfelder. Fehlende oder JSON-null-Werte in diesen Feldern dürfen die ganze Serienliste nicht mehr an der Deserialisierung scheitern lassen.
- Posterauflösung verwendet bei vorhandener MDBList-ID diese zuerst und fällt dann auf die TMDb-ID zurück. Ein fehlender MDBList-ID-Wert wird nicht mehr als numerische 0 in eine künstliche Item-ID geschrieben; die vorhandenen externen IDs bzw. die Titel-/Jahr-Fallbackkennung bleiben nutzbar.
- Der deutsche Metadaten-/Sprachrefresh aus 7.0.0.9 wurde nicht verändert.

## GitHub-Regressionstest

Test-SMD710.ps1 prüft:
- durchgängige Produkt-/Assembly-/Paketversion 7.0.0.10
- Film-E in Radarr-Orange und Serien-E in Sonarr-Hellblau anhand der Medientyperkennung
- die neue ImageEnhancer-Cachekennung v21
- nullable MDBList-Serienfelder id, release_year und year
- sichere Verarbeitung der Jahresfelder sowie Poster- und SourceId-Fallbacks
- die bestehenden Sprachrefresh-, Fallback-, gemischten Listen- und Installer-Prüfungen aus 7.0.0.9

## Noch ausstehende Zielsystemtests

1. Test-SMD710.ps1 unter Windows PowerShell 5.1 ausführen.
2. Build-And-Install.ps1 mit .NET SDK 10 oder neuer ausführen.
3. Sicherstellen, dass die Plugin-Assembly 7.0.0.10 geladen wird.
4. Eine reine E-Filmkachel und eine reine E-Serienkachel prüfen: Film orange, Serie hellblau. Auch nach Cache-Neuerstellung und in normalen sowie gemischten Listen kontrollieren.
5. Die MDBList-Serienliste Crime Shows von learysaddler öffnen. Sie muss Inhalte liefern; im Log dürfen weder SerializationException: ValueType 'System.Int32' cannot be null noch SMD-MDBLIST-SERIES: Liste 'Crime Shows' konnte nicht geladen werden auftreten.
6. Eine zweite Serienliste gleichen Namens von einem anderen Benutzer und eine gemischte MDBList-Liste stichprobenartig auf unverändertes Verhalten prüfen.
7. Die bestehenden deutschen Film- und Serienbeschreibungen sowie Poster auf unverändertes Verhalten prüfen.

Status: Quellcode und Regressionstest sind auf GitHub vorbereitet. Ein Windows-Build, die Erstellung des neuen SMD-Pakets, Installation und Emby-Laufzeittest sind noch nicht ausgeführt. Die eingecheckte SMD-Package.zip enthält noch 7.0.0.5. Die separat versionierte SMD-Setup.exe bleibt auf 0.4.1 und ist mit dem unveränderten Paketformat kompatibel; für diesen Bugfix ist kein neuer Setup-EXE-Build erforderlich.
