# Teststatus – Smart Media Discovery 7.0.0.9 / SMD Setup 0.4.1

- SMD Produkt-/Paket-/Plugin-Assemblyversion: 7.0.0.9.
- Setup-interne Version: 0.4.1 (unverändert; Setup-Code wurde nicht geändert).
- Ziel: Die Beschreibung soll sofort sichtbar bleiben. MDBList liefert einen Fallback; Emby soll ihn mit der auf dem Server bevorzugten deutschen Metadatensprache ersetzen, sobald ein passender Provider eine Overview liefert.

## Technischer Ablauf

- Die drei MDBList-Pfade liefern wieder `description` und `overview`: normale Filmlisten, normale Serienlisten und gemischte Listen. `description` hat Vorrang, `overview` ist Rückfallwert.
- SMD übergibt die MDBList-Overview unmittelbar als ChannelItemInfo-Overview. Die Kachel bleibt damit auch dann beschrieben, wenn Embys Metadatenanbieter keine passende Beschreibung finden.
- Der Sprach-Bridge setzt `BaseItem.PreferredMetadataLanguage` vor dem direkten Aufruf von `IProviderManager.RefreshFullItem(item, ...)` auf Embys bevorzugte Sprache. Die Eigenschaft wird auf genau der Item-Instanz gesetzt, die Emby anschließend verarbeitet.
- Der Bridge wartet auf den ersten Emby-Metadatenlauf in der Refresh-Queue. Queue und Fortschritt verwenden `BaseItem.InternalId`, die von der Emby-API erwartete numerische ID.
- Nach erfolgreichem Emby-Refresh ersetzt eine nichtleere Emby-Overview den MDBList-Fallback. Bleibt die Overview leer oder tritt ein Fehler auf, wird der Fallback wiederhergestellt. Ein Item wird erst dann als für diese Sprache erledigt markiert, wenn Emby tatsächlich eine Overview geliefert hat.
- `ImageRefreshMode.ValidationOnly` verhindert den Abruf entfernter Bildanbieter. Der Metadatenrefresh läuft mit `MetadataRefreshMode.FullRefresh`, `ReplaceAllMetadata=false` und `ForceSave=true`; die vorhandenen Poster werden nicht neu geladen.
- Zusätzlich reagiert der Bridge auf den erfolgreichen Abschluss des Emby-Tasks `RefreshInternetChannels`. Nach dessen Abschluss lädt SMD für bereits gespeicherte MDBList-Einträge die betroffenen MDBList-Seiten selbst erneut. Dadurch werden die aktuellen Fallbacktexte auch dann wieder beschafft, wenn eine frühere SMD-Version die gespeicherte Overview geleert hatte. Der Nutzer muss dafür nicht jede Listen-Kachel erneut öffnen.
- Die Nachladung berücksichtigt normale Film-, normale Serien- und gemischte MDBList-Listen. Sie sucht gezielt nach bereits in Emby gespeicherten Items, damit nicht die vollständigen konfigurierten Listen unnötig in die Bibliothek übernommen werden.
- Abwärtskompatibilität: Bereits vorhandene Items aus 7.0.0.5 werden über ihre alten Movie-IDs bzw. den vorhandenen `SmdSeriesDiscovery`-Marker erkannt. Sonarr-Suchergebnisse werden ausgeschlossen.
- Der Marker `smd-mdblist-language-refresh-v3` wird pro Item und Sprache erst nach erfolgreicher Emby-Overview geschrieben.

## Unveränderte Kennungen

- Channel-DataVersion 81
- Artwork-URL-Revision 610
- ImageEnhancer-Cachekennung v20
- übrige Filmquellen: Metadatenmarker v48
- MDBList-Filmmarker v2
- MDBList-Sprachmarker v3
- Gateway 0.9.0
- Setup 0.4.1

## GitHub-Regressionstest

`Test-SMD709.ps1` prüft:
- durchgängige Produkt-/Assembly-/Paketversion 7.0.0.9
- direkte Sprachrefresh-Planung aus allen drei MDBList-Pfaden
- den Listener auf den erfolgreichen Emby-Task `RefreshInternetChannels`
- erneutes Laden der MDBList-Fallbackbeschreibungen für bereits gespeicherte Filme und Serien
- Kompatibilität mit älteren 7.0.0.5-Channel-IDs und Provider-Markern
- Übernahme von Embys bevorzugter Metadatensprache und direkter Refresh derselben gespeicherten Item-Instanz
- Warteprüfung über Embys Refresh-Queue und laufenden Refresh-Fortschritt
- vollständigen Metadatenrefresh ohne entfernten Bildrefresh und ohne globales Ersetzen aller Felder
- Wiederherstellung des MDBList-Fallbacks, falls Emby keine Overview liefert
- poster+description-Abfragen für normale Filme, normale Serien und gemischte MDBList-Listen
- unveränderte Cache-, Artwork-, Gateway- und Installer-Kennungen

## Separater offener Fehler

Der zuvor angesprochene fehlerhafte MDBList-Serienlistenfall bleibt ausdrücklich offen und ist nicht Bestandteil der Sprachkorrektur.

## Noch ausstehende Zielsystemtests

1. `Test-SMD709.ps1` unter Windows PowerShell 5.1 ausführen.
2. `Build-And-Install.ps1` mit .NET SDK 10 oder neuer ausführen.
3. SMD 7.0.0.9 in Emby installieren.
4. In Emby die geplante Aufgabe **Refresh Channels** erfolgreich ausführen.
5. Im Emby-Serverlog `SMD-METADATA-LANGUAGE` kontrollieren: erfolgreicher Channelrefresh, neu geladene Fallbackseiten, Sprachrefresh gestartet und anschließend `Overview=vorhanden` mit Quelle `Emby` oder `MDBList`.
6. Verifizieren, dass Filme und Serien deutsche Inhaltsangaben erhalten und die Poster unverändert bleiben.

Status: Der neue Quellcode ist auf GitHub vorbereitet. Ein Windows-Build und ein Emby-Laufzeittest stehen noch aus; die vorhandenen Downloads `SMD-Package.zip` und `SMD-Setup.exe` bleiben bis dahin auf 7.0.0.5.
