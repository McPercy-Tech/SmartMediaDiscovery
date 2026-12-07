# Teststatus – Smart Media Discovery 7.0.0.8 / SMD Setup 0.4.1

- SMD Produkt-/Paket-/Plugin-Assemblyversion: **7.0.0.8**.
- Setup-interne Version: **0.4.1** (unverändert; Setup-Code wurde nicht geändert).
- Zweck dieses Updates: MDBList liefert weiterhin Listenmitgliedschaft, Filmkennungen und Poster. Film-Inhaltsangaben werden nicht mehr aus MDBList übernommen, sondern Emby überlassen, damit dessen konfigurierte Metadatenanbieter die eingestellte Sprache verwenden können.
- Geänderte Pfade: MDBListClient.cs, MDBListMixedClient.cs, SmartMediaDiscoveryChannel.cs, Projekt-/Build-/Versionsdateien, Test-SMD708.ps1, Changelog und Paketdokumentation.
- Unveränderte Daten-/Artwork-Kennungen: Channel-DataVersion **81**, Artwork-URL-Revision **610**, ImageEnhancer-Cachekennung **v20**, Gateway **0.9.0**.
- Der bisherige Metadatenmarker **v48** bleibt für andere Filmquellen bestehen. MDBList-Filme verwenden zusätzlich den Marker **metadata-refresh-mdblist-v2**.

## Inhaltliche Prüfung

- Normale MDBList-Filmlisten fordern nur noch Poster an; die Filmfelder `description` und `overview` werden nicht mehr übernommen.
- Gemischte MDBList-Listen ignorieren die Filmbeschreibung, behalten aber unverändert die vorhandene Serienbeschreibung.
- `CreateMovieItem` setzt für MDBList-Filme `Overview = null`. Das Feld wird nicht gesperrt.
- Der listenbezogene Film-Item-Schlüssel bleibt stabil; ein neuer MDBList-spezifischer Refreshmarker fordert eine erneute Metadatenabfrage für bestehende Items an.
- Andere Filmquellen und die Serienverarbeitung bleiben unverändert.
- Die Diagnose `SMD-MDBLIST-MOVIE-ITEM` protokolliert die Sprachstrategie ohne Beschreibungstext.

## Noch ausstehende Zielsystemtests

1. `Test-SMD708.ps1` unter Windows PowerShell 5.1 ausführen.
2. `Build-ReleasePackage.ps1` mit .NET SDK 10 oder neuer ausführen (oder `Build-And-Install.ps1` für den direkten Entwickler-Build und die lokale Installation verwenden).
3. SMD 7.0.0.8 in Emby installieren und einen Film aus einer normalen sowie – falls konfiguriert – einer gemischten MDBList-Liste prüfen.
4. Im Emby-Serverlog `SMD-MDBLIST-MOVIE-ITEM` prüfen: `MDBListOverview=ignoriert`, `EmbyOverview=leer` und beim ersten Lauf nach dem Update `ForceUpdate=True`.
5. Verifizieren, dass Emby die Film-Inhaltsangabe in der eingestellten Sprache über seine Metadatenanbieter bezieht. Das kann nur der Laufzeittest auf dem Zielserver belegen.

**Status:** GitHub-Quelländerungen und Regressionstest sind vorbereitet. Hier wurde kein Windows-Build und kein Emby-Laufzeittest ausgeführt. Die vorhandenen Downloads `SMD-Package.zip` und `SMD-Setup.exe` bleiben bis zum erfolgreichen Zielsystemtest auf 7.0.0.5.
