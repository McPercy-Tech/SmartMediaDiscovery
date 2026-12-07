# Teststatus – Smart Media Discovery 7.0.0.7 / SMD Setup 0.4.1

- SMD Produkt-/Paket-/Plugin-Assemblyversion: **7.0.0.7**.
- Setup-interne Version: **0.4.1** (unverändert; Setup-Code wurde nicht geändert).
- Zweck dieses Quellupdates: Die MDBList-Filmverarbeitung soll sich bei Item-Identität und einmaligem Metadaten-Refresh an der bewährten Listenkennung der Serien orientieren.
- Geänderte Pfade: SmartMediaDiscoveryChannel.cs, Versions-/Builddateien, Test-SMD707.ps1, Changelog und Test-/Paketdokumentation.
- Unveränderte Daten-/Artwork-Kennungen: Channel-DataVersion **81**, Artwork-URL-Revision **610**, ImageEnhancer-Cachekennung **v20**, Gateway **0.9.0**.
- Der bisherige Metadatenmarker **v48** bleibt für andere Filmquellen bestehen. MDBList-Filme verwenden zusätzlich den separaten Marker **metadata-refresh-mdblist-v1**.

## Inhaltliche Prüfung

- Normale MDBList-Filmlisten übergeben list.FolderKey an CreateMovieItem().
- Gemischte MDBList-Listen übergeben dieselbe Listenkennung an denselben Film-Erzeugungspfad.
- Die Film-Item-ID enthält jetzt die stabile Listenkennung. Zwei Listen mit demselben Anzeigenamen, aber verschiedenen Besitzern, erhalten getrennte Emby-IDs.
- Der einmalige Metadatenmarker für MDBList ist pro Listenkennung und Film-ID getrennt. Damit erhalten vorhandene Einträge einen neuen Metadaten-Refresh, ohne alle übrigen Filmquellen global zurückzusetzen.
- Overview wird nicht mit LockedFields gesperrt. Embys Metadatenanbieter dürfen eine anfängliche MDBList-Beschreibung später verbessern oder durch eine deutsche Beschreibung ersetzen.
- Das neue Log SMD-MDBLIST-MOVIE-ITEM dokumentiert pro Film die Listenkennung, Item-ID, ob ein Beschreibungstext vorhanden ist, dessen Zeichenanzahl und die Refresh-Entscheidung. Der Text selbst wird nicht protokolliert.
- Die bisherige Serienverarbeitung bleibt unverändert.

## Noch ausstehende Zielsystemtests

1. Test-SMD707.ps1 unter Windows PowerShell 5.1 ausführen.
2. Build-ReleasePackage.ps1 mit .NET SDK 10 oder neuer ausführen (oder Build-And-Install.ps1 für den direkten Entwickler-Build und die lokale Installation verwenden).
3. SMD 7.0.0.7 in Emby installieren und 12 Dates bis Weihnachten in mindestens einer normalen und – falls konfiguriert – einer gemischten MDBList-Liste prüfen.
4. Im Emby-Serverlog SMD-MDBLIST-MOVIE-ITEM prüfen: eindeutige Listenkennung/Item-ID, Beschreibung=vorhanden und beim ersten Lauf ForceUpdate=True.
5. Nach einem späteren Emby-Metadaten-Refresh kontrollieren, dass die Beschreibung weiterhin aktualisiert werden kann und nicht durch SMD gesperrt ist.

**Status:** GitHub-Quelländerungen vorbereitet und statisch auf String-/Pfadübereinstimmung geprüft. Hier wurde kein Windows-Build und kein Emby-Laufzeittest ausgeführt. Die vorhandenen Downloads SMD-Package.zip und SMD-Setup.exe bleiben bis zum erfolgreichen Zielsystemtest auf 7.0.0.5.
