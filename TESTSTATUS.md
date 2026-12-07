# Teststatus – Smart Media Discovery 7.0.0.7 / SMD Setup 0.4.1

- SMD Produkt-/Paket-/Plugin-Assemblyversion: **7.0.0.7**.
- Setup-interne Version: **0.4.1** (unverändert; Setup-Code wurde nicht geändert).
- Zweck dieses Quellupdates: Eindeutige MDBList-Film-Item-IDs und eine sprachneutrale Film-Overview-Übergabe. MDBList-Textbeschreibungen werden bei Filmen nicht mehr als Emby-Overview übernommen.
- Geänderte Pfade: MDBListClient.cs, MDBListMixedClient.cs, SmartMediaDiscoveryChannel.cs, Versions-/Builddateien, Test-SMD707.ps1, Changelog und Test-/Paketdokumentation.
- Unveränderte Daten-/Artwork-Kennungen: Channel-DataVersion **81**, Artwork-URL-Revision **610**, ImageEnhancer-Cachekennung **v20**, Gateway **0.9.0**.
- Der bisherige Metadatenmarker **v48** bleibt für andere Filmquellen bestehen. MDBList-Filme verwenden zusätzlich den separaten Marker **metadata-refresh-mdblist-v2**.

## Inhaltliche Prüfung

- Normale MDBList-Filmlisten übergeben list.FolderKey an CreateMovieItem().
- Gemischte MDBList-Listen übergeben dieselbe Listenkennung an denselben Film-Erzeugungspfad.
- Die Film-Item-ID enthält jetzt die stabile Listenkennung. Zwei Listen mit demselben Anzeigenamen, aber verschiedenen Besitzern, erhalten getrennte Emby-IDs.
- Der einmalige Metadatenmarker für MDBList ist pro Listenkennung und Film-ID getrennt. Damit erhalten vorhandene Einträge einen neuen Metadaten-Refresh, ohne alle übrigen Filmquellen global zurückzusetzen.
- Normale MDBList-Filmlisten übernehmen keine Beschreibung mehr. Gemischte Listen behalten die Serienbeschreibung, ignorieren aber MDBList-Overview bei Filmen.
- Bei MDBList-Filmen bleibt `Overview` leer und ungesperrt, damit Embys konfigurierte Metadatenanbieter die Beschreibung in der eingestellten Sprache laden können.
- Das neue Log `SMD-MDBLIST-MOVIE-ITEM` dokumentiert pro Film die Listenkennung, Item-ID, das Ignorieren der MDBList-Beschreibung, das leere Emby-Overview und die Refresh-Entscheidung.
- Die bisherige Serienverarbeitung bleibt unverändert.

## Noch ausstehende Zielsystemtests

1. Test-SMD707.ps1 unter Windows PowerShell 5.1 ausführen.
2. Build-ReleasePackage.ps1 mit .NET SDK 10 oder neuer ausführen (oder Build-And-Install.ps1 für den direkten Entwickler-Build und die lokale Installation verwenden).
3. SMD 7.0.0.7 in Emby installieren und 12 Dates bis Weihnachten in mindestens einer normalen und – falls konfiguriert – einer gemischten MDBList-Liste prüfen.
4. Im Emby-Serverlog SMD-MDBLIST-MOVIE-ITEM prüfen: eindeutige Listenkennung/Item-ID, MDBListOverview=ignoriert, EmbyOverview=leer und beim ersten Lauf ForceUpdate=True.
5. Nach einem späteren Emby-Metadaten-Refresh kontrollieren, dass die Beschreibung weiterhin aktualisiert werden kann und nicht durch SMD gesperrt ist.

**Status:** GitHub-Quelländerungen vorbereitet und statisch auf String-/Pfadübereinstimmung geprüft. Hier wurde kein Windows-Build und kein Emby-Laufzeittest ausgeführt. Die vorhandenen Downloads SMD-Package.zip und SMD-Setup.exe bleiben bis zum erfolgreichen Zielsystemtest auf 7.0.0.5.
