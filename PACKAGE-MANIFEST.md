# Paketmanifest – Smart Media Discovery 7.0.0.11

> **Aktueller Quellstand auf `main`: 7.0.0.11 (neues Binärpaket noch nicht erstellt).** Die eingecheckte `Release/SMD-Package.zip` enthält noch SMD 7.0.0.5. Das Setup bleibt separat mit Version 0.4.1 versioniert; seine sichtbare Paketversionsanzeige und der Deinstallations-Fallback wurden im Quellcode auf 7.0.0.11 angepasst. Für ein konsistentes Release müssen daher `SMD-Package.zip` und `SMD-Setup.exe` neu gebaut werden. Die Setup-Versionsnummer bleibt 0.4.1.

- Paketversion des aktuellen Quellstands: `7.0.0.11`
- Plugin-Assembly im aktuellen Quellstand: `SmartMediaDiscovery.ChannelPoC.dll`, Version `7.0.0.11`
- Setup-interne Version: `0.4.1` (eigenständige Windows-x64-Anwendung)
- Channel-DataVersion: `81` (unverändert, kein Cache-Reset)
- Artwork-URL-Revision: `610` (unverändert)
- Metadatenmarker: `v48` für übrige Filmquellen; MDBList-Filmmarker `metadata-refresh-mdblist-v2`; MDBList-Sprachmarker `smd-mdblist-language-refresh-v4`
- ImageEnhancer-Cachekennung: `v21` (für die E-Farbkorrektur aktualisiert)
- Gateway: `SMD.SearchGateway`, Version `0.9.0` (unveränderter Begleitprozess)
- Zielsystem: Emby Server `4.10.x`, Windows x64
- Buildvoraussetzung: .NET SDK `10` oder neuer (nur für Entwicklung/Release-Erstellung)
- Direkter Entwicklerweg: `Build-And-Install.ps1`
- SMD-Release-Paket: `Build-ReleasePackage.ps1` (Ausgabe `Release\SMD-Package.zip`; Setup sucht dort automatisch)
- Eigenständige Setup-EXE: `Build-Setup.ps1` (Ausgabe direkt im Projekt-Hauptverzeichnis)
- Setup-Funktionen: Installieren, Aktualisieren, Reparieren und Deinstallieren über eine gemeinsame Engine
- `Test-SMDSetup.ps1`: statische Setup-Prüfungen (read-only; Anzahl wird dynamisch ausgegeben)
- `Test-SMD705.ps1`: historische statische Prüfung des 7.0.0.5-Stands (read-only)
- `Test-SMD706.ps1`: historische statische Regressionprüfung der MDBList-Filmbeschreibungen und Versionierung (read-only)
- `Test-SMD707.ps1`: historische statische Prüfung des Zwischenstands 7.0.0.7 (read-only)
- `Test-SMD708.ps1`: historische statische Prüfung des Zwischenstands 7.0.0.8 (read-only)
- `Test-SMD709.ps1`: historische statische Regressionprüfung der Channel-Refresh-Anbindung, MDBList-Fallbacks und Emby-Sprachweitergabe (read-only)
- `Test-SMD710.ps1`: historische statische Regressionprüfung der E-Badge-Farben und nullable MDBList-Seriendaten (read-only)
- `Test-SMD711.ps1`: aktuelle statische Regressionprüfung der Marker-Fingerprints und des Sprachrefreshs nach automatischem Emby-Channel-Refresh (read-only)
- `Test-SMD705-Endpoint.ps1`: Liveprüfung von Gateway-Health und 20 Artwork-Endpunkten
- `Verify-Package.ps1`: prüft Vollständigkeit, Windows-PowerShell-5.1-Kodierung, Versionen, Firewall-/Konfigurationsdialoge und Rechtstexte

## 7.0.0.11 – Persistenter Sprachrefresh nach Emby-Kanalrefresh

- Aktueller Quellstand auf main: 7.0.0.11; noch nicht als Binärpaket veröffentlicht.
- Der Sprach-Bridge wartet batchweise auf das Ende von Embys automatischen Metadatenläufen, bevor er Marker prüft.
- Danach wird jedes gespeicherte MDBList-Item erneut aus Embys Datenbank geladen.
- Sprachmarker v4 speichern bevorzugte Sprache und SHA-256-Fingerprint der zuletzt erfolgreich gelieferten Overview. Ein Marker überspringt den Refresh nur bei weiterhin identischem Beschreibungstext.
- Wird eine lokalisierte Beschreibung beim automatischen Channel-Refresh durch den englischen MDBList-Fallback ersetzt, erkennt SMD die Abweichung und startet den gezielten Emby-Refresh erneut.
- Normale MDBList-Serienlisten und Serien in gemischten Listen verwenden denselben Pfad. Sonarr-Suchergebnisse bleiben ausgeschlossen.
- Channel-DataVersion 81, Artwork-Revision 610, ImageEnhancer v21, MDBList-Metadatenmarker v2, Gateway 0.9.0 und Setup 0.4.1 bleiben unverändert.
- Test-SMD711.ps1 prüft Markerformat, SHA-256-Vergleich, Reihenfolge nach dem Channel-Refresh und Versionierung.
- Windows-Build, Paket-Erstellung, Setup-Build, Installation und Emby-Neustart-/Channel-Refresh-Laufzeittest stehen noch aus.

## 7.0.0.10 – MDBList-Serienrobustheit und E-Badge-Farben

- Aktueller Quellstand auf main: 7.0.0.10; noch nicht als Binärpaket veröffentlicht.
- Reine Emby-E-Treffer werden medientypabhängig dargestellt: Film Radarr-orange, Serie Sonarr-hellblau.
- Die ImageEnhancer-Cachekennung lautet v21, damit bereits gerenderte E-Filmcover neu aufgebaut werden.
- Die MDBList-Serienfelder id, release_year und year sind nullable. Fehlende oder null-Zahlenwerte in einzelnen API-Einträgen führen nicht mehr zum Deserialisierungsabbruch der kompletten Seriendatenseite.
- Posterauflösung fällt von der MDBList-ID auf die TMDb-ID zurück; fehlt eine MDBList-ID, kann die bestehende externe ID bzw. Titel-/Jahr-Fallbackkennung verwendet werden.
- Channel-DataVersion 81, Artwork-Revision 610, Metadatenmarker, Gateway 0.9.0 und Setup 0.4.1 bleiben unverändert.
- Test-SMD710.ps1 prüft die beiden Fehlerkorrekturen und die Versionierung.
- Windows-Build, Paket-Erstellung, Setup-Build, Installation und Emby-Laufzeittest stehen noch aus. Die eingecheckte `Release/SMD-Package.zip` ist noch 7.0.0.5; die vorhandene Setup-EXE zeigt ebenfalls noch den alten Paketstand. Nach der Quellenanpassung müssen beide Artefakte neu gebaut werden.

## 7.0.0.9 – Deutsche MDBList-Metadaten für Filme und Serien

- Aktueller Quellstand auf main: 7.0.0.9; noch nicht als Binärpaket veröffentlicht.
- Film-, Serien- und gemischte MDBList-Abfragen fordern wieder `poster,description` an. `description` wird bevorzugt, `overview` bleibt Rückfallwert.
- MDBList-Overviews bleiben als sichtbare Fallbacks auf den Emby-Kanalitems erhalten. Eine erfolgreiche Emby-Overview in der bevorzugten Server-Sprache ersetzt den Fallback; falls Emby keine Overview liefert oder der Refresh fehlschlägt, wird der Fallback wiederhergestellt.
- Nach erfolgreichem Emby-Task `RefreshInternetChannels` lädt SMD die zu bereits gespeicherten MDBList-Einträgen gehörenden Seiten für Filme, Serien und gemischte Listen erneut. Der Nutzer muss nicht jede einzelne MDBList-Kachel erneut öffnen.
- Bereits gespeicherte 7.0.0.5-Einträge werden über ihre ursprünglichen Movie-IDs und vorhandenen Series-ProviderIds erkannt; Sonarr-Suchergebnisse bleiben ausgeschlossen.
- Der Bridge setzt PreferredMetadataLanguage auf der gespeicherten Item-Instanz und ruft IProviderManager.RefreshFullItem direkt auf demselben Objekt auf.
- Optionen: Full metadata refresh, ImageRefreshMode.ValidationOnly (keine entfernten Bildanbieter), ReplaceAllMetadata=false; Poster bleiben unangetastet.
- Marker `smd-mdblist-language-refresh-v3` wird je Item und Sprache erst nach erfolgreicher Emby-Overview geschrieben.
- Channel-DataVersion 81, Artwork-Revision 610, ImageEnhancer v20, Gateway 0.9.0 und Setup 0.4.1 bleiben unverändert.
- Separater bekannter Serienlistenfehler bleibt ausdrücklich offen und ist nicht Bestandteil dieser Sprachkorrektur.
- Test-SMD709.ps1 prüft die TaskCompleted-Anbindung, den Fallback-Reload, alte IDs, die Sprachweitergabe, poster+description-API-Abfragen und die unveränderte Installationslogik.
- Die vorhandenen Binärartefakte bleiben auf 7.0.0.5, bis ein neuer Windows-Build und Emby-Laufzeittest erfolgreich geprüft wurden.

## 7.0.0.8 – Sprachrichtige MDBList-Film-Inhaltsangaben über Emby (unzureichender Zwischenstand)

- Der Zwischenstand 7.0.0.8 ließ Film-Overviews leer, übergab aber die Server-Metadatensprache nicht ausdrücklich an Emby-Kanaleinträge.
- Dadurch blieben Film-Inhaltsangaben leer; Serienbeschreibungen wurden weiterhin aus MDBList bezogen und waren bei den Stichproben englisch.
- Dieser Ansatz wurde in 7.0.0.9 durch den Sprach-Bridge und poster-only-Abfragen für Film- und Serienlisten korrigiert.
- Die Binärartefakte blieben auf 7.0.0.5.

## 7.0.0.7 – MDBList-Film-Item-IDs und erste Beschreibungsübernahme

- Film-Item-IDs wurden um die stabile FolderKey-Listenkennung erweitert, damit gleichnamige Listen unterschiedlicher Besitzer eigene Emby-Einträge erhalten.
- Der damalige einmalige MDBList-Metadatenmarker war `metadata-refresh-mdblist-v1`; andere Filmquellen behielten `v48`.
- Die erste Version übernahm MDBList-Beschreibungen als Overview. Weil die Quellbeschreibung nicht zuverlässig die Emby-Spracheinstellung berücksichtigt, wird dies in 7.0.0.8 korrigiert.
- Die bestehenden Binärartefakte blieben auf 7.0.0.5; 7.0.0.7 wurde hier nur als Quellstand vorbereitet.

## 7.0.0.5 – Konsolidierter Gesamtstand

- Vollständiges Quellpaket auf Basis des zuvor erfolgreich geprüften SMD-7.0.0.3-Stands; die SMD-Funktionslogik, Navigation, Artworks, Integrationen und Suchlogik bleiben unverändert.
- Produkt-, Paket-, Plugin-Assembly-, File- und InformationalVersion wurden konsistent auf `7.0.0.5` gesetzt.
- Sämtliche Setup-0.4.1-Abschlussänderungen und beide Validator-Korrekturen sind direkt in den Quellstand integriert. Das Ergebnisobjekt des Paketvalidators führt das geprüfte Manifest jetzt ausdrücklich mit; die Setup-Prüfung deckt diesen dateiübergreifenden Vertrag zusätzlich ab. Es müssen keine vorherigen Fix-/Patch-ZIPs mehr angewendet werden.
- Das eigenständige Setup 0.4.1 enthält Firewall-/UAC-Erklärung vor der Windows-Abfrage, manuelle Alternative, ausdrückliche lokale Beschränkung des Backend-Ports, Konfigurationsauswahl bei der Deinstallation mit zusätzlicher Bestätigung sowie Lizenz- und Drittanbieterhinweise.
- Setup 0.4.0 wurde auf Windows x64 erfolgreich gebaut; der Nutzer hat damit Deinstallation und Neuinstallation praktisch geprüft. Die Option zum gezielten Löschen der SMD-Konfiguration wurde bewusst nicht destruktiv getestet.
- Für SMD 7.0.0.4 / Setup 0.4.0 liefen 43 statische Setup-Prüfungen, die Paketprüfung sowie Setup- und Release-Build erfolgreich. Beim anschließenden Update meldete Windows jedoch eine von einem anderen Prozess gesperrte native `libSkiaSharp.dll`; auch der Rollback meldete deshalb einen Zusatzfehler.
- Setup 0.4.1 und SMD 7.0.0.5 enthalten die hier beschriebene neue DLL-Sperr-/Rollback-Logik. Dieser neue Stand ist noch nicht auf Windows gebaut oder zur Laufzeit getestet.
- Channel-DataVersion `81`, Artwork-URL-Revision `610`, Metadatenmarker `v48`, ImageEnhancer-Cachekennung `v20` und Gateway `0.9.0` bleiben unverändert, um unnötige Cache-Neuerstellungen zu vermeiden.

## Vorheriger Stand 7.0.0.3 – Setup 0.4.0 Abschluss

7.0.0.3 war der Quellstand, auf dem Setup 0.4.0 finalisiert, unter Windows gebaut und anschließend vom Nutzer durch Deinstallation und Neuinstallation praktisch geprüft wurde. Die Korrekturen aus Setup 0.4.0 und die Validator-Anpassungen wurden in 7.0.0.5 integriert. Setup 0.4.1 ergänzt ausschließlich die neue Update-/Rollback-Absicherung für gemeinsam genutzte SkiaSharp-Dateien. Die SMD-Funktionsbasis blieb unverändert.

## Historischer Stand 7.0.0.2 – Variable Gateway-Ports und Installationsmigration

7.0.0.2 führte die dynamische Gateway-Portmigration ein: Embys bisheriger lokaler HTTP-Port wurde zum Gateway-Client-Port, ein freier Backend-Port wurde gesucht, `PublicPort` blieb unverändert und die Deinstallation stellte den ursprünglichen HTTP-/Proxy-/UPnP-Zustand wieder her. Dieser getestete Stand ist die unveränderte Funktionsbasis von 7.0.0.5.

## 7.0.0.1 – MDBList-Serienbeschreibungen

- Korrektur der Serienlisten-Antwort: `append_to_response=poster,description`; `description` wird in Emby als `Overview` abgebildet, `overview` bleibt Rückfallwert.
- Die Serien-Einträge gemischter MDBList-Listen erhalten dieselbe Korrektur. Movie-Einträge in gemischten Listen werden im bisherigen Umfang belassen.
- Beschreibungsmengen werden im bestehenden Diagnosefeld protokolliert. MDBList-Seiten-Cachekennungen wurden passend angehoben.
- Keine Änderungen an Artworks, Navigationsstruktur, Emby-IDs, Channel-DataVersion `81`, Artwork-URL-Revision `610`, Gateway oder UI.

## 7.0.0.0 – Reines Versionsrelease

- Unveränderter Quell- und Funktionsstand aus 6.0.10; Produkt-/Paketversion sowie Plugin-Assembly-, File- und InformationalVersion wurden auf `7.0.0.0` angehoben; die User-Agent-Versionskennungen verwenden die Major-Version `7`.
- Keine Funktions-, UI-, Artwork-, Cache- oder Gateway-Konfigurationsänderung gegenüber 6.0.10. Channel-DataVersion `81`, Artwork-URL-Revision `610` und sämtliche Emby-Item-IDs bleiben unverändert.

## Übernommener Funktions- und Artwork-Stand aus 6.0.10

- Der obere Banner `SMART MEDIA DISCOVERY` der Kacheln Benachrichtigungen und Über SMD wurde geometrisch pixelgenau an `nav-filme.png` angeglichen.
- Nur die beiden zugehörigen PNG-Dateien geändert; die übrigen 18 Artworks sind byte-identisch mit 6.0.9.
- Cache-Revisionen: neue IDs `notifications-root-v4` und `about-v4`; Channel-DataVersion `81`; Artwork-URL-Revision `610`. Die vorherigen Item-IDs bleiben als Routing-Aliase erhalten.
- Der Lidarr-Hinweis und alle Funktionsbereiche bleiben unverändert.

## 6.0.9 – Artwork-Korrekturen und Lidarr-Hilfe

- Basiert auf dem 6.0.8-Quellstand und enthält nur die zwei freigegebenen Navigations-Artwork-Korrekturen sowie den gekürzten technischen Lidarr-Hinweis.
- Neue Hauptkachel-IDs für Benachrichtigungen und Über SMD; vorherige IDs bleiben als Routing-Aliase erhalten.
- Neue Musik-Hilfe-ID; Channel-DataVersion `80` und Artwork-URL-Revision `609`.
- Keine Funktionsänderung an Radarr, Sonarr, Lidarr, Benachrichtigungen oder Gateway.

## 6.0.8 – Dokumentationshinweis zur Emby-Lidarr-Darstellung

- Ergänzt die Musik-Hilfe um die technische Erklärung, warum Lidarr-Künstler innerhalb der Emby-Kanalsuche als Foto-Medieneinträge und in der Typanzeige weiterhin als „Video“ erscheinen können. Die Kanal-Schnittstelle bietet keinen nativen Person-/Künstlertyp; Such-, Herz- und Bestandslogik bleiben unverändert.
- Musik-Hilfe-Item-ID erneuert; Channel-DataVersion `79` bewirkt die Aktualisierung der Hilfebeschreibung. Artwork-URL-Revision bleibt `608`.
- Produkt-/Paketversion `6.0.8`, Plugin-Assembly `6.0.8.0`. Keine Funktionsänderung an Radarr, Sonarr, Lidarr, Benachrichtigungen oder Gateway.

## 6.0.7 – Lidarr-Fallback und Artwork-Feinschliff (Cache-Fix-Nachlieferung)

- Aktualisiertes Quellpaket derselben Produkt-/Assemblyversion `6.0.7` / `6.0.7.0`; es ist kein Sprung auf `6.0.8`.

- Produkt-/Paketversion `6.0.7`, Plugin-Assembly `6.0.7.0`.
- Lidarr-Künstlerhistorie: bevorzugte `/api/v1/history/artist`-Route, HTTP-404-Fallback auf die paginierte `/api/v1/history`-Route mit `artistIds`-Filter; strikte Prüfung der zurückgegebenen Künstler-ID.
- Lidarr-Monitor: einmaliger Fallback-Hinweis und fünfminütiger Retry-/Log-Cooldown nach einem fehlgeschlagenen History-Abruf.
- Einheitliche gut lesbare Kopfzeile für die Hauptkachel Benachrichtigungen, About-SMD und alle neun Hilfe-Artworks; Film-Popcorn auf drei Artworks in Dunkelblau/Cyan und Weiß/ice-blue angepasst.
- Channel-DataVersion `78`, Artwork-URL-Revision `608`; geänderte Artwork-Kacheln erhalten neue Emby-Item-IDs, damit vorhandene Primary-Bilder nicht wiederverwendet werden. Unveränderte Serien-/Musik-Hauptkacheln behalten ihre bisherigen IDs. Gateway-/Sucharchitektur, Emby-Ports und Plattformbanner bleiben unverändert.

## 6.0.6 – Navigations-Artwork und dynamische Listen-Cover

- Wartungsrelease auf Basis des letzten 6.0.5-TestFix1-Quellstands; keine neue Produktgeneration.
- Sechs vorgesehene Hauptbereiche bleiben erhalten. Die Anzeigereihenfolge wird Emby überlassen.
- Hauptkachel-Artworks für Filme, Serien, Filme + Serien, Musik und Benachrichtigungen; Über SMD und seine neun Hilfe-Unterkacheln bleiben in IDs, Artwork-Zuordnung und damaliger Gestaltung unverändert.
- Radarr-, Sonarr- und Lidarr-Suche verwenden ein identisches, neutrales `SUCHE`-Artwork.
- Die Einstiegskacheln in Filme und Serien heißen sichtbar **MDB-Listen** und verwenden dasselbe Artwork. Konfigurationsfeldnamen bleiben kompatibel.
- Sonstige Listen erhält eigenes festes Artwork.
- Einzelne MDBList-Film-, Serien- und gemischte Listenordner haben weder eine feste Bild-URL noch eine feste SMD-Artwork-Provider-Zuordnung. Emby kann das erste verfügbare Cover des ersten Listeneintrags verwenden.
- Einmalige, eng begrenzte Emby-Cachemigration entfernt alte virtuelle MDBList-Ordner, die noch `SmdArtwork=mdblist-root` oder `SmdArtwork=mdblist-list` tragen, damit gespeicherte starre Cover nicht erhalten bleiben.
- Die alten statischen Ressourcen `mdblist-root.png` und `mdblist-list.png` sind aus dem aktiven Asset-Satz und der Projekt-Einbettung entfernt.
- Acht Navigations-Artworks, neun Hilfe-Artworks, About-SMD und zwei Fallbackgrafiken (20 PNG-Dateien) sind eingebettet und über die feste Whitelist des internen PNG-Endpunkts verfügbar.
- Cache-Revisionen: Channel-DataVersion `76`, Artwork-URL `v=606`, Metadatenmarker `v48`, ImageEnhancer `v20`.
- Originalposter- und Fallbackpfade für Film-, Serien-, Künstler- und Benachrichtigungseinträge bleiben erhalten.
- Bannerfarben, -typografie und -geometrie unverändert: Radarr orange, Sonarr hellblau, Lidarr grün.
- Sucharchitektur unverändert: maximal 15.000 ms SMD-Vorwartezeit, danach Emby-Freigabe/Hintergrundfortsetzung; 500-ms-Debounce. Herz-Handoff und Benachrichtigungslogik bleiben erhalten.

## Paketinhalt

- Vollständiger Plugin- und Gateway-Quellcode.
- 20 eingebettete PNG-Ressourcen.
- Build-/Installations- und Deinstallationsskripte.
- Zehn Benutzeranleitungen.
- `Test-SMD609.ps1`: statische Quelltext- und Paketprüfung.
- `Test-SMD609-Endpoint.ps1`: Live-Prüfung aller 20 PNG-Endpunkte nach dem Emby-Neustart.
- Historische Testskripte der Vorversionen bleiben zur Nachvollziehbarkeit enthalten.
- README, Changelog, Regressionstestplan und Teststatus.

## Paketgrenze

Das ZIP enthält Quellcode und Build-/Installationsskripte, jedoch keine vorgebaute Plugin-DLL oder Gateway-EXE. Der tatsächliche Windows-Build, die Installation und die Emby-/Client-Laufzeittests müssen auf dem Zielrechner ausgeführt werden.

## Release-Rechtstexte

- `LICENSE.md`: SMD-eigene Source-Available-Bereitstellung mit nicht-kommerziellen Nutzungsbedingungen; keine OSI-anerkannte Open-Source-Lizenz.
- `THIRD-PARTY-NOTICES.md`: Komponentenübersicht und Lizenztexte/-verweise.
- `ThirdPartyNotices\dotnet\LICENSE.txt` und `ThirdPartyNotices.txt`: von der lokalen .NET-Installation übernommene Runtime-Lizenzdateien.
- Die genannten Dateien liegen im Release-Verzeichnis; die Rechts- und Hinweisdokumente werden zusätzlich im Root der SMD-Package.zip mitgeführt.


## 7.0.0.5 Update-/Rollback-Schutz
- Identische SkiaSharp-2.88.9-Dateien werden nicht erneut kopiert.
- Abweichende gemeinsame DLLs werden vor Änderungen auf Dateisperren geprüft.
- Plugin- und Skia-Dateien werden atomar ausgetauscht und wiederhergestellt.
