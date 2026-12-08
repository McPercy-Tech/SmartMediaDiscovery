# Teststatus – Smart Media Discovery 7.0.0.9 / SMD Setup 0.4.1

- SMD Produkt-/Paket-/Plugin-Assemblyversion: 7.0.0.9.
- Setup-interne Version: 0.4.1 (unverändert; Setup-Code wurde nicht geändert).
- Ziel: MDBList-Beschreibungen unabhängig von der Sprache der MDBList-API nicht mehr direkt übernehmen. Stattdessen soll Emby Film- und Serien-Inhaltsangaben über seine eigenen Metadatenanbieter in der serverseitig bevorzugten Sprache beziehen.

## Technischer Ablauf

- Emby LibraryManager überspringt seine ItemAdded-/ItemUpdated-Ereignisse für SourceType.Channel. Der Sprachrefresh hängt deshalb nicht mehr an solchen Events.
- Die drei MDBList-Seitenpfade rufen SmdChannelMetadataLanguageBridge.Schedule(items) direkt auf: normale Filmlisten, normale Serienlisten und gemischte Listen.
- Der Bridge-Helfer sucht die gespeicherten Kanalitems über den SmdMDBList-ProviderId-Marker und ihre ExternalId. Er wartet danach, bis Embys erster automatischer Metadatenrefresh nicht mehr queued oder aktiv ist. Für Queue und Fortschritt wird die interne numerische ID über ILibraryManager.GetInternalId aus der BaseItem-Guid ermittelt.
- Auf derselben gespeicherten BaseItem-Instanz setzt SMD PreferredMetadataLanguage aus Embys PreferredMetadataLanguage, ersatzweise UICulture. Da die Eigenschaft nicht dauerhaft serialisiert wird, erfolgt der Aufruf direkt über IProviderManager.RefreshFullItem(item, ...) und nicht über eine neue ID-basierte Queue.
- Vor diesem Refresh werden Overview geleert und DateLastRefreshed zurückgesetzt; die Änderung wird mit ILibraryManager.UpdateItem(item, parent, ItemUpdateType.MetadataEdit) gespeichert. Die Optionen lauten MetadataRefreshMode.FullRefresh, ImageRefreshMode.ValidationOnly, ReplaceAllMetadata=false, ForceSave=true. ValidationOnly unterbindet den Abruf entfernter Bildanbieter.
- Der Refresh lässt die vorhandenen Bilder unangetastet und ersetzt keine bestehenden Metadatenfelder, die der neue Provider nicht liefert. Er soll die leere Overview über die konfigurierten TMDb-/TVDb-Anbieter in der gewählten Sprache neu befüllen.
- Der Marker smd-mdblist-language-refresh-v2 wird erst nach abgeschlossenem Refresh im Emby-ProgramData pro Item und Sprache geschrieben. Bei Änderung der bevorzugten Sprache entsteht ein eigener Marker.
- Normale MDBList-Filme und -Serien sowie gemischte MDBList-Einträge übernehmen keine fremdsprachigen Beschreibungen mehr. Sie fordern nur Poster an und überlassen Inhaltsangaben Emby.

## Unveränderte Kennungen

- Channel-DataVersion 81
- Artwork-URL-Revision 610
- ImageEnhancer-Cachekennung v20
- übrige Filmquellen: Metadatenmarker v48
- MDBList-Filmmarker v2
- MDBList-Sprachmarker v2
- Gateway 0.9.0
- Setup 0.4.1

## GitHub-Regressionstest

Test-SMD709.ps1 prüft:
- durchgängige Produkt-/Assembly-/Paketversion 7.0.0.9
- direkte Planung des Sprachrefreshs aus allen drei MDBList-Pfaden
- Übernahme von Embys bevorzugter Metadatensprache und direkter Refresh derselben gespeicherten Item-Instanz
- Warteprüfung über Embys Refresh-Queue und laufenden Refresh-Fortschritt
- vollständigen Metadatenrefresh mit ImageRefreshMode.ValidationOnly, ohne Abruf entfernter Bildanbieter und ohne globales Ersetzen aller Felder
- einmaligen Sprachmarker pro Item/Sprache
- poster-only-Abfragen für normale Filme, normale Serien und gemischte MDBList-Listen
- unveränderte Cache-, Artwork-, Gateway- und Installer-Kennungen

## Separater offener Fehler

Der zuvor angesprochene fehlerhafte MDBList-Serienlistenfall bleibt ausdrücklich offen und ist nicht Bestandteil der Sprachkorrektur.

## Noch ausstehende Zielsystemtests

1. Test-SMD709.ps1 unter Windows PowerShell 5.1 ausführen.
2. Build-ReleasePackage.ps1 mit .NET SDK 10 oder neuer ausführen (oder Build-And-Install.ps1 für den direkten Entwickler-Build und die lokale Installation verwenden).
3. SMD 7.0.0.9 in Emby installieren.
4. Eine neue und eine bereits bekannte MDBList-Filmseite sowie eine normale und gemischte Serienliste öffnen.
5. Im Emby-Serverlog SMD-METADATA-LANGUAGE prüfen: gespeichertes Item gefunden, erster Emby-Refresh beendet, Sprachrefresh gestartet und anschließend Overview=vorhanden.
6. Verifizieren, dass Filme und Serien deutsche Inhaltsangaben erhalten. Das kann nur der Laufzeittest auf dem Zielserver belegen.

Status: GitHub-Quelländerungen und Regressionstest sind vorbereitet. Hier wurde kein Windows-Build und kein Emby-Laufzeittest ausgeführt. Die vorhandenen Downloads SMD-Package.zip und SMD-Setup.exe bleiben bis zum erfolgreichen Zielsystemtest auf 7.0.0.5.
