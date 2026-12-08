# Teststatus – Smart Media Discovery 7.0.0.9 / SMD Setup 0.4.1

- SMD Produkt-/Paket-/Plugin-Assemblyversion: **7.0.0.9**.
- Setup-interne Version: **0.4.1** (unverändert; Setup-Code wurde nicht geändert).
- Ziel: MDBList-Beschreibungen in beliebiger API-Sprache nicht mehr direkt übernehmen. Stattdessen soll Emby Film- und Serien-Inhaltsangaben in seiner serverseitig bevorzugten Metadatensprache beziehen.
- Ursache laut Emby-Quellcodeprüfung: Channel-Einträge werden außerhalb normaler Bibliotheksordner verwaltet. `LibraryManager.GetLibraryOptions(item)` fällt für sie auf neue Standardoptionen zurück. Die globale bevorzugte Metadatensprache wird nicht automatisch wie bei Items in einer regulären Bibliothek vererbt.
- Lösung: `SmdChannelMetadataLanguageBridge` setzt `BaseItem.PreferredMetadataLanguage` bei ItemAdding/ItemUpdated aus `ServerConfiguration.PreferredMetadataLanguage`, ersatzweise `UICulture`. Bestehende MDBList-Items erhalten einmalig `Overview = null` und `DateLastRefreshed = default`, damit der nachfolgende ChannelManager-Refresh die Metadatenprovider erneut ausführt.
- Der persistente Marker `smd-mdblist-language-refresh-v1` wird unter Embys ProgramData pro Item und Sprache geführt.
- Normale Serienlisten und gemischte MDBList-Listen fordern nur Poster an. Film- und Serienbeschreibungen von MDBList werden nicht übernommen.
- Neue MDBList-Items erhalten den Kennzeichner `SmdMDBList`; ältere Items werden zusätzlich über ihre bisherigen Provider-/ExternalId-Kennungen erkannt.
- Separater offener Fehlerpunkt: Der bereits angesprochene fehlerhafte MDBList-Serienlistenfall ist nicht Teil dieses Fixes und bleibt noch zu analysieren.

## Unveränderte Kennungen

- Channel-DataVersion **81**
- Artwork-URL-Revision **610**
- ImageEnhancer-Cachekennung **v20**
- übrige Filmquellen: Metadatenmarker **v48**
- MDBList-Filmmarker **v2**
- MDBList-Sprachmarker **v1**
- Gateway **0.9.0**
- Setup **0.4.1**

## GitHub-Regressionstest

`Test-SMD709.ps1` prüft:
- durchgängige Produkt-/Assembly-/Paketversion 7.0.0.9
- Übernahme von Embys bevorzugter Metadatensprache für neue und bestehende Kanaleinträge
- einmaliges Leeren alter Inhaltsangaben und erneutes Auslösen des Emby-Metadatenlaufs
- Erkennung von MDBList-Filmen und -Serien ohne Eingriff in andere Filmquellen oder Sonarr-Suchergebnisse
- poster-only-Abfragen für normale Serien- und gemischte MDBList-Listen
- unveränderte Cache-, Artwork-, Gateway- und Installer-Kennungen

## Noch ausstehende Zielsystemtests

1. `Test-SMD709.ps1` unter Windows PowerShell 5.1 ausführen.
2. `Build-ReleasePackage.ps1` mit .NET SDK 10 oder neuer ausführen (oder `Build-And-Install.ps1` für den direkten Entwickler-Build und die lokale Installation verwenden).
3. SMD 7.0.0.9 in Emby installieren.
4. Eine neue und eine bereits bekannte MDBList-Filmseite sowie eine normale und gemischte Serienliste öffnen.
5. Im Emby-Serverlog `SMD-METADATA-LANGUAGE` prüfen: bevorzugte Sprache, einmaliger Refresh bestehender Einträge und anschließende Metadatenprovider-Aktivität.
6. Verifizieren, dass Filme und Serien deutsche Inhaltsangaben erhalten. Das kann nur der Laufzeittest auf dem Zielserver belegen.

**Status:** GitHub-Quelländerungen und Regressionstest sind vorbereitet. Hier wurde kein Windows-Build und kein Emby-Laufzeittest ausgeführt. Die vorhandenen Downloads `SMD-Package.zip` und `SMD-Setup.exe` bleiben bis zum erfolgreichen Zielsystemtest auf 7.0.0.5.
