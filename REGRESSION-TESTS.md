# Regressionstests – Smart Media Discovery 7.0.0.11

## 7.0.0.11 – Sprachrefresh nach automatischem Emby-Kanalrefresh

- [ ] Emby vollständig beenden und neu starten; den automatisch gestarteten Channel-Refresh vollständig durchlaufen lassen.
- [ ] Nach dem Channel-Refresh bleiben Serienbeschreibungen in mehreren reinen MDBList-Serienlisten in der bevorzugten Emby-Metadatensprache.
- [ ] Dasselbe gilt für sämtliche Serien-Einträge in gemischten MDBList-Listen.
- [ ] Im Emby-Log ist zu erkennen, dass SMD nach dem Channel-Refresh auf das Ende der automatischen Item-Metadatenläufe wartet, die gespeicherten Items erneut lädt und erst anschließend den Sprachmarker prüft.
- [ ] Wenn die gespeicherte Overview gegenüber dem letzten SHA-256-Fingerprint abweicht, wird ein erneuter gezielter Emby-Metadatenrefresh gestartet.
- [ ] Der Marker v4 enthält die bevorzugte Sprache und den Fingerprint der zuletzt erfolgreich gelieferten Overview.
- [ ] Ein zweiter Neustart ohne Änderung der lokalisierten Beschreibung löst keinen unnötigen erneuten Metadatenrefresh für bereits aktuelle Items aus.
- [ ] Alte Sprachmarker v3 werden einmalig nicht weiterverwendet; normale MDBList-Serien und gemischte Serien durchlaufen die neue Prüfung.
- [ ] Poster, Film-Beschreibungen, E-Badge-Farben, Radarr-/Sonarr-Bestandslogik und nicht-MDBList-Quellen bleiben unverändert.
- [ ] Channel-DataVersion 81, Artwork-URL-Revision 610, ImageEnhancer v21, MDBList-Sprachmarker v4, Gateway 0.9.0 und SMD Setup 0.4.1 bleiben unverändert.

Abnahmehinweis: `Test-SMD711.ps1` prüft die statische Quelltextlogik. Nur der echte Emby-Neustart-/Channel-Refresh-Test auf dem Windows-Zielsystem bestätigt, dass die Beschreibungen im laufenden Betrieb dauerhaft lokalisiert bleiben.

## 7.0.0.10 – MDBList-Nullwerte und E-Badge-Farben

- [ ] Reine Emby-Treffer (E) auf Filmkacheln werden Radarr-orange dargestellt.
- [ ] Reine Emby-Treffer (E) auf Serienkacheln werden Sonarr-hellblau dargestellt.
- [ ] Radarr-Zustände (R, E+R, R?) und Sonarr-Zustände (S, E+S, S?) behalten ihre bisherigen Plattformfarben; Lidarr-Zustände (L, NEU) bleiben Lidarr-grün.
- [ ] Die ImageEnhancer-Cachekennung v21 sorgt dafür, dass alte blaue Film-E-Bilder nicht aus dem Cache weiterverwendet werden.
- [ ] Serienlisten mit id:null, fehlendem id, release_year:null, year:null oder fehlenden Jahresfeldern lassen sich deserialisieren.
- [ ] Ein Serieneintrag ohne MDBList-ID, aber mit TMDb-, TVDb- oder IMDb-ID bleibt anhand der externen ID eindeutig.
- [ ] Poster werden bei vorhandener MDBList-ID anhand dieser ID und ersatzweise anhand der TMDb-ID gefunden.
- [ ] Ein Serieneintrag ohne MDBList-ID und ohne externe IDs verwendet weiterhin die Titel-/Jahr-Fallbackkennung statt mdblist-0.
- [ ] Die MDBList-Serienliste Crime Shows des Benutzers learysaddler liefert Inhalte; es tritt keine SerializationException wegen eines null-Werts für System.Int32 mehr auf.
- [ ] Eine andere Liste gleichen Namens (z. B. garycrawfordgc) und gemischte MDBList-Listen bleiben unbeeinflusst.
- [ ] Die deutschen MDBList-Beschreibungen, der Emby-Sprachrefresh, vorhandene Poster und nicht-MDBList-Quellen bleiben unverändert.
- [ ] Channel-DataVersion 81, Artwork-URL-Revision 610, MDBList-Sprachmarker v3, Gateway 0.9.0 und SMD Setup 0.4.1 bleiben unverändert.

Abnahmehinweis: Statische Quelltextprüfungen ersetzen weder den Windows-.NET-Build noch den Test im Emby-Laufzeitbetrieb. Diese Punkte sind erst nach tatsächlicher Ausführung als bestanden zu markieren.



## 7.0.0.5 – Update- und Rollback-Stabilisierung / SMD Setup 0.4.1

- [ ] `Build-Setup.ps1` legt die einzige `SMD-Setup.exe` im Projekt-Hauptverzeichnis ab und entfernt eine alte Kopie unter `Release`.
- [ ] Die Setup-EXE findet `SMD-Package.zip` neben sich oder automatisch im Unterordner `Release`; bei Weitergabe hat ein benachbartes Paket Vorrang.

- [ ] `Test-SMDSetup.ps1` meldet alle Prüfungen bestanden und 0 fehlgeschlagen; einschließlich Skia-Hashprüfung, Dateisperren, atomarem Austausch und Rollback.
- [ ] `Verify-Package.ps1` läuft vollständig durch; alle Pflichtdateien, 20 Artworks und PowerShell-Kodierungen sind vorhanden.
- [ ] `Test-SMD705.ps1` bestätigt die Produkt-/Paket-/Assemblyversion `7.0.0.5`, die unveränderten Cache-/Artwork-Kennungen und die neue Updateabsicherung.
- [ ] `Build-Setup.ps1` erstellt `SMD-Setup.exe` direkt im Projekt-Hauptverzeichnis (Setup-Version `0.4.1`).
- [ ] `Build-ReleasePackage.ps1` erstellt `Release\SMD-Package.zip` (SMD `7.0.0.5`) mit Manifest, SHA-256 und Rechtstexten; Setup findet das Paket dort automatisch.
- [ ] Bei einem normalen Update werden byte-identische SkiaSharp-2.88.9-Dateien nicht überschrieben; ein vorhandener Datei-Handle darf dadurch keinen Kopiervorgang auslösen.
- [ ] Bei einer abweichenden, aber gesperrten Skia-Datei wird vor Backups, Plugin-Kopie, Gateway-Verschiebung und Portänderung verständlich abgebrochen.
- [ ] Wenn die Skia-Dateien ersetzt werden müssen, werden Staging-Kopie und atomarer Austausch verwendet; die Mutationsflags werden erst nach erfolgreichem Austausch gesetzt.
- [ ] Ein nachfolgender Fehler stellt zuvor geänderte Dateien atomar wieder her; eine nicht veränderte, gesperrte Datei wird nicht in den Rollback einbezogen.
- [ ] Der direkte Entwickler-Build `Build-And-Install.ps1` verwendet dieselbe Skia-Hash- und Dateisperrenprüfung.
- [ ] Setup-Dialog erklärt die Firewallregeln vor der UAC-Abfrage; manuelle Alternative bleibt möglich.
- [ ] Backend-Port wird als ausschließlich lokal bezeichnet und nicht als LAN-/Internetfreigabe eingerichtet.
- [ ] Deinstallation behält die Konfiguration standardmäßig; die Option zum Löschen zeigt erkannte Dateipfade und verlangt eine zusätzliche Bestätigung.
- [ ] Deinstallation und anschließende Neuinstallation laufen erfolgreich; Plugin-Konfiguration/API-Schlüssel bleiben bei Auswahl „Behalten“ erhalten.
- [ ] Gateway-Health und alle 20 Artwork-Endpunkte liefern nach Installation gültige Antworten.

**Hinweis:** Diese Punkte sind der Abnahmekatalog für 7.0.0.5. Sie gelten erst nach Ausführung auf Windows als bestanden. Die Datei enthält keine Behauptung, dass diese neue Fassung hier bereits gebaut oder im Emby-Laufzeitbetrieb getestet wurde.

## 7.0.0.2 – Variable Gateway-Ports und Installation

### Upgrade des bestehenden 7.0.0.1-Servers

- [ ] Vor dem Update ProgramData und `config\system.xml` vollständig sichern; Emby vollständig beenden.
- [ ] `Verify-Package.ps1` und `Test-SMD702.ps1` laufen ohne Fehler.
- [ ] Die vorhandene Portmigration mit Client `8096` und Backend `8097` wird erkannt und bleibt exakt erhalten. Es wird kein neues Portpaar ausgesucht.
- [ ] `gateway-ports.json` wird erstellt/aktualisiert und enthält `ClientPort=8096`, `BackendPort=8097`.
- [ ] Die Firewallregeln `SMDSearchGateway8096` (Allow) und `SMDSearchGatewayBackend8097` (Block) bestehen die Prüfung; keine unnötigen Duplikate entstehen.
- [ ] Emby startet, die Plugin-Assembly `7.0.0.2` wird geladen und das Gateway protokolliert beide Ports.

### Neuinstallation mit abweichendem Emby-HTTP-Port

- [ ] Auf einer Testinstallation `HttpServerPortNumber` auf einen freien alternativen HTTP-Port setzen und Emby anschließend vollständig beenden.
- [ ] Installer übernimmt diesen Port als Gateway-Client-Port und wählt einen anderen freien Backend-Port.
- [ ] `PublicPort` wird nicht geändert. HTTPS-Port und HTTPS-Einstellungen bleiben unverändert; der interne Backend-Port darf nicht mit Embys lokalem HTTPS-Port kollidieren.
- [ ] `system.xml` erhält den ermittelten Backend-Port; Proxy-Modus wird für den Gateway aktiviert; UPnP wird im Rahmen der SMD-Migration deaktiviert.
- [ ] `gateway-ports.json`, `PortMigration.json` und Firewallregeln enthalten dasselbe Portpaar.
- [ ] Gateway-Health-Endpunkt antwortet auf dem Client-Port; die 20 Artwork-Endpunkte liefern über den Backend-Port HTTP 200, `image/png` und eine gültige PNG-Signatur.
- [ ] Emby `System/Info` gibt Clients den Gateway-Port und nicht den internen Backend-Port bekannt. LAN-Suche, Remote-Zugriff/Emby Connect und WebSocket-Verbindungen funktionieren.
- [ ] Emby-Client-Popups funktionieren auch bei einem Backend-Port ungleich `8097`.

### Deinstallation / Rollback

- [ ] `Uninstall.ps1` verwendet das dynamische Portpaar und entfernt genau die zugehörigen Firewallregeln.
- [ ] Embys ursprünglicher lokaler HTTP-Port, ursprüngliche Proxy-Werte und ursprünglicher UPnP-Wert werden wiederhergestellt. `PublicPort` bleibt unverändert.
- [ ] Die ursprüngliche `system.xml`-Sicherung und das ausgelagerte Gateway-Verzeichnis bleiben als Rückfallebene erhalten.
- [ ] Nach Neustart ist Emby ohne SMD-Gateway direkt über den ursprünglichen HTTP-Port erreichbar.

### Unveränderte Funktionen

- [ ] Radarr-, Sonarr- und Lidarr-URLs/Ports bleiben unverändert und funktionieren weiterhin über die separat gespeicherten SMD-Einstellungen.
- [ ] MDBList-Serienbeschreibungen und Beschreibungen gemischter Listen sind weiterhin beim ersten Laden vorhanden.
- [ ] Globale Suche, Debounce `500 ms`, Such-Vorwartezeit `15000 ms`, Cover, Statusbanner, Artworks und Navigation zeigen keine Regression.
- [ ] Radarr-/Sonarr-/Lidarr-Hinzufügen, Bestandskennzeichen und Benachrichtigungshistorie funktionieren wie unter 7.0.0.1.

**Hinweis:** Die alternierende Port-Neuinstallation ist auf einem separaten/Test-Emby-Programmdatenverzeichnis durchzuführen. Sie sollte nicht durch manuelles Ändern der produktiven Portkonfiguration erprobt werden.

## 7.0.0.1 – MDBList-Beschreibungsfix

- [ ] Plugin-Assembly wird als `7.0.0.1` geladen; Produkt-/Paketversion ist `7.0.0.1`.
- [ ] Eine konfigurierte MDBList-Serienliste lädt ihre Serien wie zuvor; `SMD-MDBLIST SERIES PAGE` protokolliert `Serienbeschreibungen` größer als null, sofern die MDBList-Antwort Beschreibungen enthält.
- [ ] Ein neu geladener Serieneintrag zeigt die Inhaltsangabe bereits beim ersten Laden, ohne manuellen Metadaten-Refresh in Emby.
- [ ] Für eine gemischte MDBList-Liste werden Serienbeschreibungen übernommen; `SMD-MIXED-LIST-RESPONSE` protokolliert die Zahl der Serienbeschreibungen.
- [ ] Film-Einträge in gemischten Listen behalten die bisherige Darstellung; es wird keine neue Film-Overview-Behandlung eingeführt.
- [ ] Eine Antwort ohne `description`, aber mit `overview`, nutzt weiterhin `overview` als Rückfallwert.
- [ ] Reihenfolge, Poster, IDs und Bestandskennzeichen der MDBList-Listen bleiben erhalten.
- [ ] Channel-DataVersion `81`, Artwork-URL-Revision `610`, Navigation, Artworks, Gateway-Ports `8096`/`8097` und Debounce `500 ms` bleiben unverändert.
- [ ] Bestehende Radarr-, Sonarr-, Lidarr-, globale Suche-, Benachrichtigungs- und Bannerfunktionen auf Regression prüfen.

## 7.0.0.0 – Abnahme des unveränderten 6.0.10-Stands

- [ ] Plugin-Assembly wird als `7.0.0.0` geladen; Produkt-/Paketversion ist `7.0.0.0`.
- [ ] Channel-DataVersion startet mit `81`; Artwork-URL-Revision lautet `610`.
- [ ] Die oberen `SMART MEDIA DISCOVERY`-Banner von Benachrichtigungen und Über SMD stimmen in Position, Größe, Rundung, Schrift und Abstand exakt mit Filme überein.
- [ ] Motive und untere Banner der beiden Kacheln sind erhalten geblieben.
- [ ] Die 18 übrigen Artwork-PNGs sind unverändert.
- [ ] Alle 20 Artwork-Endpunkte liefern HTTP 200, `image/png` und gültige PNG-Daten; neue URL-Revision `v=610` ist sichtbar.
- [ ] Der freigegebene Lidarr-Hinweis bleibt unter Über SMD → Musik sichtbar.


## 6.0.9 – freigegebene Artwork-Korrekturen und Lidarr-Hinweis

- [ ] Plugin-Assembly wird als `6.0.9.0` geladen; Produkt-/Paketversion ist `6.0.9`.
- [ ] Channel-DataVersion startet mit `80`; Artwork-URL-Revision lautet `609`.
- [ ] **Benachrichtigungen** zeigt den dunklen Außenrand, den nach innen versetzten cyanfarbenen Rahmen und den kurzen cyanfarbenen Abschlussstrich unter dem Banner.
- [ ] **Über SMD** zeigt das verkleinerte/nach oben gesetzte Zentralmotiv mit sichtbar mehr Abstand zum unveränderten unteren Banner.
- [ ] Kopfzeile, Rahmen, Symbole, Farben, Text und Banner der beiden Artworks wirken sauber und nicht abgeschnitten; die restlichen Haupt- und Hilfe-Artworks bleiben unverändert.
- [ ] Emby lädt die neuen IDs `notifications-root-v3` und `about-v3`; keine doppelten alten Kacheln bleiben sichtbar. Die alten IDs `notifications-root-v2` und `about-v2` werden weiterhin als Übergangs-Aliase akzeptiert.
- [ ] Unter **Über SMD → Musik** steht der gekürzte Hinweis: Künstler-Suchergebnisse aus Lidarr werden in Emby mit dem Medientyp „Video“ angezeigt; es bleiben Künstler-Treffer; eine separate Anzeige als Künstler ist über die verwendete Emby-Kanalschnittstelle nicht möglich.
- [ ] Musik-Hilfe wird mit der neuen Item-ID `smd-help-music-6-0-9-photo-v4` geladen; keine alte doppelte Hilfe-Kachel bleibt zurück.
- [ ] Lidarr-Suchergebnisse behalten Künstlerbild/Foto-Detailansicht, grüne L-/NEU-Kennzeichen und die Herz-Favorit-Übergabe.
- [ ] Alle 20 Artwork-Endpunkte liefern HTTP 200, `image/png` und gültige PNG-Daten; neue URL-Revision `v=609` ist sichtbar.
- [ ] Radarr-/Sonarr-/Lidarr-Suche, globale Suche, Herz-Übergaben und Benachrichtigungen funktionieren wie in 6.0.8.
- [ ] Gateway-Ports `8096`/`8097`, 15-Sekunden-Schutzgrenze und 500-ms-Debounce bleiben unverändert.
- [ ] Keine anderen Assets, Suchlogiken, Integrationen oder Benachrichtigungsfunktionen wurden verändert.


## Historische Regressionstests für 6.0.8 – Lidarr-Hinweis und Versionsaktualisierung

- [ ] Plugin-Assembly wird als `6.0.8.0` geladen; Produkt-/Paketversion ist `6.0.8`.
- [ ] Channel-DataVersion startet mit `79`; Artwork-URL-Revision bleibt `608`.
- [ ] Unter **Über SMD → Musik** erklärt die Hilfe, dass Emby-Kanalsuchergebnisse für Lidarr-Künstler mangels nativem Person-/Künstlertyp als Foto-Medieneinträge bereitgestellt werden und die Typanzeige dennoch „Video“ zeigen kann.
- [ ] Die Musik-Hilfe wird nach dem Update mit der neuen Item-ID geladen; keine doppelte alte Musik-Hilfe-Kachel bleibt zurück.
- [ ] Lidarr-Suchergebnisse behalten Künstlerbild/Foto-Detailansicht, grüne L-/NEU-Kennzeichen und die Herz-Favorit-Übergabe.
- [ ] Es gibt keine Änderung am Lidarr-Suchverhalten, Benachrichtigungsumfang, den Artwork-Dateien, Gateway-Ports oder der globalen Suche.


## Historische Regressionstests – 6.0.7: Lidarr-History und Artwork-Feinschliff

- [ ] Plugin-Assembly wird als `6.0.7.0` geladen; Produkt-/Paketversion ist `6.0.7`.
- [ ] Nach dem ersten Kanalaufruf wird Channel-DataVersion `78` wirksam; Artwork-URLs verwenden `v=608`.
- [ ] Nur geänderte feste Artwork-Kacheln werden mit neuen IDs ausgegeben: Filme, Filme + Serien, Benachrichtigungen, About-SMD und MDB-Listen-Einstiege. Serien-/Musik-Hauptkacheln behalten `series-root` bzw. `music-root`.
- [ ] Alle neun Hilfeeinträge verwenden neue IDs: sieben `photo-v3` sowie Musik und Filme + Serien `photo-v2`; im Log erscheinen `SMD-CHANNEL-ARTWORK: GetImage` oder `SMD-ARTWORK-ENDPOINT` für die neuen PNGs.
- [ ] Alte IDs der geänderten Kacheln bleiben als Übergangs-Aliase routbar, werden aber nicht mehr in den aktuellen Root-Listen ausgegeben.
- [ ] Alle 20 Artwork-Endpunkte liefern HTTP 200, `image/png` und eine gültige PNG-Signatur.
- [ ] Die Kopfzeile `SMART MEDIA DISCOVERY` ist auf der Hauptkachel **Benachrichtigungen**, **Über SMD** und allen neun Hilfe-Kacheln so groß und klar wie auf **Filme**, **Serien** und **Musik**; Titel, Icons, Nummern und Kachelstruktur bleiben erhalten.
- [ ] Popcorn-Verpackung auf **Filme**, **Filme + Serien** und **MDB-Listen** ist Dunkelblau/Cyan; Popcorn selbst wirkt weiß/ice-blue. Keine roten Streifen bleiben sichtbar.
- [ ] Lidarr-Monitor ruft zunächst `/api/v1/history/artist` ab. Bei HTTP 200 werden aktuelle Künstlerereignisse ausgewertet.
- [ ] Wenn die Spezialroute HTTP 404 liefert, wird automatisch `/api/v1/history` mit `artistIds=<LidarrArtistId>` verwendet; keine anderen Künstlerereignisse werden übernommen.
- [ ] Bei erfolgreichem Fallback erscheint pro Künstler nur ein Warnhinweis; danach keine wiederholten 404-Fehler alle 20 Sekunden.
- [ ] Wenn auch die paginierte Historie fehlschlägt, wird der nächste Versuch für den betroffenen Künstler fünf Minuten ausgesetzt; andere aktive Künstler bleiben unabhängig.
- [ ] Testablauf für Queen (oder einen anderen über SMD hinzugefügten Künstler): Künstler hinzugefügt, Download gestartet, Queue leer, Track importiert; Ereignisse erscheinen genau einmal im Benachrichtigungsverlauf.
- [ ] Radarr-/Sonarr-Benachrichtigungen, globale Suche und Radarr-/Sonarr-/Lidarr-Suche auf Regression prüfen.
- [ ] Gateway bleibt auf Client-Port `8096` und internem Emby-Backend `8097`; 15-Sekunden-Schutzgrenze und 500-ms-Debounce bleiben unverändert.
- [ ] Es wird kein Trakt-Test als Bestandteil der SMD-Abnahme durchgeführt.


## 6.0.6 – Navigations-Artwork, dynamische Listen-Cover und Funktionsregressionen

### Paket und Version
- [ ] Plugin-Assembly wird als `6.0.6.0` geladen; Produkt-/Paketversion ist `6.0.6`.
- [ ] Channel-DataVersion 76 sorgt nach `Refresh Internet Channels` für Aktualisierung der alten Navigations-/Bild-Caches.
- [ ] Beim ersten Root-Aufruf protokolliert `SMD-ARTWORK-MIGRATION` die einmalige Entfernung alter virtueller MDBList-Ordner mit den früheren Markierungen `mdblist-root` und `mdblist-list`; andere Emby-Medien und externe Radarr-/Sonarr-/Lidarr-Daten bleiben unberührt.
- [ ] Artwork-Endpunkt `GET http://127.0.0.1:8097/emby/SMD/Artwork/{Asset}?v=606` liefert die 20 freigegebenen PNG-Assets mit HTTP 200 und `Content-Type: image/png`.
- [ ] Unbekannte Assetnamen und Dateisystempfade werden abgewiesen.
- [ ] Log zeigt, dass acht Navigationsgrafiken, neun Hilfe-Grafiken, About-SMD und beide Fallbackgrafiken in der Assembly vorhanden sind.

### Hauptkacheln und feste Navigations-Artworks
- [ ] Hauptseite enthält genau die vorgesehenen sechs Einstiege: **Benachrichtigungen**, **Filme**, **Filme + Serien**, **Serien**, **Musik** und **Über Smart Media Discovery**. Keine alten oder doppelten Navigationskacheln bleiben sichtbar.
- [ ] Emby bestimmt die Anzeigereihenfolge; SMD erzwingt keine eigene Sortierung.
- [ ] **Filme** zeigt das freigegebene Filme-Artwork.
- [ ] **Serien** zeigt das freigegebene Serien-Artwork.
- [ ] **Filme + Serien** zeigt das freigegebene kombinierte Artwork.
- [ ] **Musik** zeigt das freigegebene Musik-Artwork.
- [ ] **Benachrichtigungen** zeigt dauerhaft das eigene Benachrichtigungs-Artwork und nicht das Cover der letzten Meldung.
- [ ] **Über Smart Media Discovery** und alle neun Unterkacheln sehen exakt wie vor 6.0.6 aus; IDs und Artwork-Zuordnungen sind unverändert.

### Unterkacheln und einheitliche Namen
- [ ] **Filme → Radarr-Suche**, **Serien → Sonarr-Suche** und **Musik → Lidarr-Suche** verwenden dasselbe universelle Artwork `SUCHE`.
- [ ] **Filme → MDB-Listen** und **Serien → MDB-Listen** tragen exakt den sichtbaren Kachelnamen `MDB-Listen` und verwenden dasselbe Artwork.
- [ ] Das tatsächliche Plugin-Einstellungsfeld `MDBList-Filmlisten` und das Feld `MDBList-Serienlisten` bleiben unverändert; gespeicherte URLs werden weiterhin gelesen.
- [ ] **Filme → Sonstige Listen** zeigt das eigene Artwork `SONSTIGE LISTEN`; die enthaltenen eingebauten Filmkategorien bleiben verfügbar.
- [ ] **Musik** enthält nur die Unterkachel **Lidarr-Suche**.

### Dynamische Cover der einzelnen Listen
- [ ] In **Filme → MDB-Listen** erhalten einzelne konfigurierte Film-Listen-Kacheln weder ein festes SMD-Cover noch eine feste SMD-Artwork-Provider-ID; Emby zeigt automatisch das erste verfügbare Cover des ersten Filmeintrags.
- [ ] In **Serien → MDB-Listen** erhalten einzelne Serien-Listen-Kacheln weder ein festes SMD-Cover noch eine feste SMD-Artwork-Provider-ID; Emby zeigt automatisch das erste verfügbare Cover des ersten Serieneintrags.
- [ ] In **Filme + Serien** erhalten einzelne gemischte Listen-Kacheln weder ein festes SMD-Cover noch eine feste SMD-Artwork-Provider-ID; Emby zeigt automatisch das erste verfügbare Cover des ersten Listeneintrags.
- [ ] Nach einer Änderung der Listenreihenfolge bzw. des ersten Eintrags wird nach **Refresh Internet Channels** das zugehörige dynamische erste Cover aktualisiert.
- [ ] Nach dem ersten Root-Aufruf in 6.0.6 sind die alten gespeicherten `mdblist-root`-/`mdblist-list`-Primary-Bilder aus 6.0.5 verschwunden; die neu aufgebauten Listenordner erhalten stattdessen Emby-eigene dynamische Cover.
- [ ] Bei allen Listen sind die eigentlichen Inhalte weiterhin mit den verfügbaren Quellpostern, Bestandskennzeichen und Statusbannern ausgestattet.
- [ ] Nach `Refresh Internet Channels` sind keine alten/doppelten Test-Kacheln aus früheren Artwork-Versuchen mehr sichtbar. Es erscheinen nur die aktuelle Soll-Struktur und die vom Nutzer konfigurierten Listen.

### Fallback-Cover und Statusbanner – Muss-Abnahme
- [ ] Radarr-Suchergebnis ohne Quellposter und ohne nutzbares Emby-Poster zeigt die neutrale Hochkant-Ersatzgrafik plus oranges Statusbanner.
- [ ] Sonarr-Suchergebnis ohne Quellposter und ohne nutzbares Emby-Poster zeigt die neutrale Hochkant-Ersatzgrafik plus hellblaues Statusbanner.
- [ ] Lidarr-Künstler ohne Quellbild und ohne nutzbares Emby-Bild zeigt die quadratische neutrale Photo-Ersatzgrafik plus grünes L-/NEU-Banner.
- [ ] Benachrichtigung ohne gespeichertes Poster zeigt je Quelle den passenden Fallback und anschließend das Quellenbanner.
- [ ] Vorhandene Original-ImageUrls werden bevorzugt; ein echtes Provider-/Metadatenposter wird nicht durch SMD-Fallback ersetzt.
- [ ] Wird nach dem Fallback später ein echtes Metadatenposter verfügbar, ersetzt dieses den Fallback; danach wird das Banner auf dem echten Bild gerendert.
- [ ] Emby-Log enthält für eine bildlose Kachel die Kette `SMD-ARTWORK-IMAGEURL` → `SMD-ARTWORK-ENDPOINT` → `Supports für Suchkachel` → `Suchkachel-Banner erfolgreich gerendert`.
- [ ] Auf einer Bildkachel mit echtem Quellposter wird das Bild korrekt mit dem passenden Statusbanner dargestellt.

### Unveränderte Funktionen und Regressionen
- [ ] Radarr-Suche, globale Suche und Herz-Übergabe funktionieren weiterhin.
- [ ] Sonarr-Suche, globale Suche und Herz-Übergabe funktionieren weiterhin.
- [ ] Lidarr-Suche und Herz-Übergabe funktionieren weiterhin; Suche allein löst keine Übergabe aus.
- [ ] Benachrichtigungsverlauf enthält maximal 20 Einträge und Radarr-, Sonarr- und Lidarr-Ereignisse. Einzelmeldungen behalten Quellposter/Fallback und Banner.
- [ ] MDBList-Film-, Serien- und gemischte Listen laden konfigurierte Einträge und erhalten die ursprüngliche Reihenfolge.
- [ ] Globale Suche bleibt parallel/debounced; die maximale SMD-Schutzgrenze bleibt 15.000 ms und der Debounce bleibt 500 ms.
- [ ] Radarr bleibt orange, Sonarr hellblau, Lidarr grün. Bannertexte, Typografie, Schriftgröße, Geometrie und Position bleiben unverändert.
- [ ] Die neun Hilfeseiten bleiben als dieselben neun Hilfe-Kacheln mit identischen IDs und Bildern sichtbar.

## 6.0.5 – historische Abnahmepunkte (nur für den damaligen Stand)

> Dieser Abschnitt dokumentiert ausschließlich SMD 6.0.5. Die beiden Ressourcen `mdblist-root.png` und `mdblist-list.png` wurden in 6.0.6 entfernt; für die aktuelle Abnahme gilt ausschließlich der Abschnitt 6.0.6 oben.

- [ ] Plugin-Assembly wird als `6.0.5.0` geladen; Gateway bleibt auf Client-Port 8096 und internem Backend-Port 8097.
- [ ] `GET http://127.0.0.1:8097/emby/SMD/Artwork/smd-fallback-poster.png?v=605` liefert HTTP 200 und `Content-Type: image/png`.
- [ ] Derselbe Endpunkt liefert `smd-fallback-photo.png`, `about-smd.png`, `mdblist-root.png`, `mdblist-list.png` und alle neun `help-*.png`-Ressourcen.
- [ ] Ein unbekannter Assetname wird abgewiesen; der Endpunkt kann keine Dateisystempfade oder anderen Assembly-Ressourcen ausliefern.
- [ ] Radarr-Suchergebnis ohne Quellposter und ohne nutzbares Emby-Poster zeigt die neutrale Hochkant-Ersatzgrafik plus orange Statusbanner.
- [ ] Sonarr-Suchergebnis ohne Quellposter zeigt die neutrale Hochkant-Ersatzgrafik plus hellblaues Statusbanner.
- [ ] Lidarr-Künstler ohne Quellbild zeigt die quadratische neutrale Photo-Ersatzgrafik plus grünes L-/NEU-Banner.
- [ ] Benachrichtigung ohne gespeichertes Poster zeigt je Quelle den passenden Fallback und anschließend das Quellenbanner.
- [ ] Bei vorhandener Quell-ImageUrl bleiben Originalposter sichtbar und werden nicht durch ein SMD-Fallback ersetzt.
- [ ] Falls Emby nach dem Fallback noch Metadatenposter beschafft, muss ein echtes Poster das neutrale Fallback ersetzen können. Dieses Verhalten ausdrücklich mit einem Titel testen, dessen Metadatenanbieter ein Poster liefern.
- [ ] Emby-Log enthält `SMD-ARTWORK-IMAGEURL: ... Fallback zugewiesen`, `SMD-ARTWORK-ENDPOINT: PNG ausgeliefert`, danach `Supports für Suchkachel` und `Suchkachel-Banner erfolgreich gerendert`.
- [ ] About-SMD-Rootkachel, neun Hilfe-Kacheln sowie MDBList-Root-/Listen-Kacheln zeigen die vorgesehenen eigenen Bilder.
- [ ] Radarr orange, Sonarr hellblau, Lidarr grün; Bannertexte, Schrift, Geometrie, Kacheltexte und Abstände bleiben unverändert.
- [ ] Herz-Handoff, Benachrichtigungen, MDBList, globale Suche und Radarr-/Sonarr-Verarbeitung funktionieren unverändert.
- [ ] SMD-Wartezeit 15.000 ms und Such-Debounce 500 ms bleiben unverändert.




## 6.0.4 – Bildprovider-Diagnose und Kachelbilder

- [ ] Plugin lädt als `6.0.4.1`; Gateway startet unverändert auf Client-Port 8096 und internem Emby-Port 8097.
- [ ] Startdiagnose meldet `HelpArtworkEmbedded=9/9` und keine falsche Warnung wegen eines Sollwerts von sieben.
- [ ] Root-Kachel „Über Smart Media Discovery“ zeigt die neue SMD-Grafik statt des Emby-Standardordnerbilds.
- [ ] Beim Öffnen des Hilfe-Bereichs zeigen die neun vorhandenen Hilfe-Kacheln weiterhin ihre zugeordneten eingebetteten Bilder.
- [ ] Bildprovider-Log enthält `SMD-CHANNEL-ARTWORK: Supports` und `GetImage liefert PNG` für die About-/Hilfe-Kacheln.
- [ ] Radarr-Suchergebnisse ohne Cover zeigen die neutrale Hochkant-Ersatzgrafik mit unverändertem Statusbanner.
- [ ] Sonarr-Suchergebnisse ohne Cover zeigen die neutrale Hochkant-Ersatzgrafik mit unverändertem hellblauem Statusbanner.
- [ ] Lidarr-Suchergebnisse ohne Cover zeigen die quadratische neutrale Ersatzgrafik mit unverändertem grünem Statusbanner.
- [ ] Ein echter Providerposter (z. B. Sting) wird weiterhin angezeigt und nicht durch einen Fallback ersetzt; bestehendes Banner bleibt korrekt.
- [ ] Emby-Log enthält `SMD-IMAGE-ENHANCER: Supports für Suchkachel` und, wenn Emby den Enhancer ausführt, `Suchkachel-Banner erfolgreich gerendert`.
- [ ] Wenn kein `SMD-CHANNEL-ARTWORK`-Aufruf erfolgt, ist das ausdrücklich als Emby-Pipelinegrenze zu erfassen; keine weitere Änderung ohne gezielte API-Lösung.
- [ ] Radarr orange, Sonarr hellblau und Lidarr grün bleiben exakt wie in 6.0.3; Bannertexte, Schrift und Geometrie unverändert.
- [ ] Sucharchitektur, 15-Sekunden-Gateway-Grenze und 500-ms-Debounce bleiben unverändert.


## 6.0.3 – Lidarr-Herz-Fix, Cover-Fallback und einheitliche Plattformfarben

### Paket, Version und unveränderte Suche
- [ ] Plugin-Assembly wird als `6.0.3.0` geladen; Produkt-/Paketversion ist `6.0.3`.
- [ ] Channel-DataVersion 73 invalidiert die vorhandenen Cover-/Kanal-Caches.
- [ ] Gateway-Wartezeit bleibt bei 15.000 ms; Debounce bleibt bei 500 ms.
- [ ] Globale Suche, parallele Provider-Abfragen und unabhängige Provider-Refreshes sind gegenüber 6.0.2 unverändert.
- [ ] Keine Suchgeschwindigkeitsoptimierung wurde eingeführt. Zeiten direkt nach Neustart sowie nach 10–20 Minuten Laufzeit getrennt beobachten und dokumentieren.

### Lidarr-Herz-Übergabe
- [ ] In `LidarrFavoriteEventProbe` wird das Herz-Favorit-Ereignis erkannt und die MusicBrainz-ID aus dem Kanalobjekt gelesen.
- [ ] Herz aus **Musik → Lidarr-Suche** übergibt den Künstler genau einmal an Lidarr.
- [ ] Herz am separaten Lidarr-Treffer in der globalen Suche übergibt den Künstler ebenfalls genau einmal.
- [ ] Im Log tritt keine `SerializationException` mit `LidarrArtistAdd` auf.
- [ ] Lidarr bestätigt die Anlage und liefert eine Artist-ID; bereits vorhandene Künstler werden nicht erneut angelegt.
- [ ] Ohne Herz-Klick bleibt die Suche rein lesend; keine automatische Übergabe.

### Cover-Fallback über alle Plattformen
- [ ] Radarr-Suchergebnis ohne Quellposter und ohne Emby-Poster zeigt die neutrale Ersatzgrafik mit dem Filmstatusbanner.
- [ ] Sonarr-Suchergebnis ohne Quellposter und ohne Emby-Poster zeigt die neutrale Ersatzgrafik mit dem Serienstatusbanner.
- [ ] Lidarr-Künstler ohne Lidarr-Cover zeigt die neutrale Ersatzgrafik mit grünem `L`- oder `NEU`-Banner.
- [ ] Benachrichtigung ohne gespeicherte Poster-URL zeigt die neutrale Ersatzgrafik mit Quellenbanner.
- [ ] Wenn ein echtes Cover verfügbar ist, wird dieses weiterhin verwendet; der Fallback ersetzt keine vorhandenen Cover.
- [ ] Die Ersatzgrafik enthält keine zusätzlichen Texte oder Plattformlogos; das Statusbanner stammt aus dem bestehenden ImageEnhancer.

### Einheitliche Plattformfarben und unveränderte Typografie
- [ ] Radarr `R`, `E+R`, `R?`, Film-`NEU` sowie Radarr-Benachrichtigungen sind orange.
- [ ] Sonarr `S`, `E+S`, `S?`, Serien-`NEU` sowie Sonarr-Benachrichtigungen sind hellblau.
- [ ] Lidarr `L`, Künstler-`NEU` sowie Lidarr-Benachrichtigungen sind grün.
- [ ] Die Plattformfarbe bleibt bei den Benachrichtigungen unabhängig davon gleich, ob es sich um Info, Fortschritt, Erfolg oder Fehler handelt.
- [ ] Bannertexte und Kacheltexte sind unverändert.
- [ ] Schriftart, Schriftgröße, Bannerform, Geometrie und Position sind unverändert.

### Regression
- [ ] Radarr-Suche und Herz-Übergabe funktionieren weiterhin.
- [ ] Sonarr-Suche und Herz-Übergabe funktionieren weiterhin.
- [ ] Benachrichtigungshistorie enthält weiterhin maximal 20 Einträge; Radarr-, Sonarr- und Lidarr-Ereignisse sind vorhanden.
- [ ] MDBList-Film-/Serienlisten und gemischte Listen bleiben unverändert.

## 6.0.2 – Korrekturen für Lidarr, globale Suche und Badge-Farben

### Paket, Version und Migration
- [ ] Plugin-Assembly wird als `6.0.2.0` geladen; Produkt-/Paketversion ist `6.0.2`.
- [ ] Channel-DataVersion 72 invalidiert die alten MusicArtist-Ordnerkarten und das bisherige Badge-Cover.
- [ ] Update von 6.0.1 erhält alle Radarr-, Sonarr-, Lidarr-, MDBList-, Gateway- und Benachrichtigungseinstellungen sowie den bestehenden Benachrichtigungsverlauf.

### Lidarr-Künstler-Detailansicht und Übergabe
- [ ] Musik enthält weiterhin genau eine Unterkachel **Lidarr-Suche**; die vorhandene Musik-Hilfe-Kachel bleibt unverändert bestehen.
- [ ] Ein Künstler wird als eigenständiger Photo-Medieneintrag und nicht als leere `MusicArtist`-Ordnerkachel ausgegeben.
- [ ] Beim Öffnen erscheinen Künstlerbild, Name und Beschreibung in einer Detailansicht.
- [ ] Es werden keine Album- oder Song-Unterelemente angezeigt oder erzeugt.
- [ ] Das Herz-Favorit-Symbol ist in der Künstler-Detailansicht vorhanden.
- [ ] Das Herz löst die bestehende vollständige Lidarr-Künstlerübergabe aus; ohne Herz gibt es keine Übergabe.
- [ ] Die Übergabe aus einem Suchergebnis funktioniert unabhängig davon, ob die Suche per Sortierungstitel oder globaler Emby-Suche gestartet wurde.
- [ ] Bereits in Lidarr vorhandene Künstler werden nicht erneut hinzugefügt.
- [ ] MusicBrainz-IDs im GUID- und URL-Format werden gleichwertig normalisiert; bei vorhandener ID wird nicht auf einen unscharfen Namensvergleich ausgewichen.

### Globale Emby-Suche
- [ ] Bei einer globalen Suche erscheint ein Emby-Personentreffer weiterhin als normaler Emby-Eintrag.
- [ ] Der Lidarr-Künstler erscheint zusätzlich als separater Kanal-Treffer mit `L` oder `NEU`, wenn Lidarr ihn liefert.
- [ ] Der Emby-Personentreffer erhält kein Lidarr-Badge; es gibt kein `E+L`.
- [ ] Die globale Suche selbst fügt den Künstler nicht zu Lidarr hinzu.
- [ ] Der Gateway wartet standardmäßig höchstens 15 Sekunden auf die SMD-Suchläufe und den Channel-Refresh. Wenn SMD bis dahin nicht fertig ist, wird die native Emby-Suche freigegeben und der SMD-Lauf arbeitet unabhängig im Hintergrund weiter.
- [ ] Bei Überschreiten der Wartezeit wird Emby weiterhin freigegeben und die SMD-Suche im Hintergrund fortgesetzt.
- [ ] Bibliotheks-/Ordnersuchen bleiben unverändert und lösen keine SMD-Globalsuche aus.

### Badge-Farben und Rendering
- [ ] Radarr-Badges `R`, `E+R`, `R?` und Film-`NEU` bleiben orange.
- [ ] Sonarr-Badges `S`, `E+S`, `S?` und Serien-`NEU` sind hellblau.
- [ ] Lidarr-Badges `L` und Künstler-`NEU` sind identisch grün.
- [ ] Bannerform, horizontale Anordnung, Geometrie, Schrift, Textgröße und Position entsprechen weiterhin dem bestehenden Radarr-Stil.
- [ ] Durch die neue Palette werden gecachte Cover neu gerendert.

### Hilfe und Regression
- [ ] **Datenquellen** nennt Emby, Radarr, Sonarr und Lidarr.
- [ ] Die vorhandene Musik-Hilfe-Kachel und der vorhandene Lidarr-Abschnitt in den Einstellungen sind weiterhin genau einmal vorhanden.
- [ ] Lidarr-Ereignisse **Künstler hinzugefügt**, **Download läuft** und **Download abgeschlossen** erscheinen weiterhin in der gemeinsamen Benachrichtigungshistorie.
- [ ] Radarr-Suche, Radarr-Herz-Übergabe, Radarr-Banner und Radarr-Benachrichtigungen bleiben funktionsfähig.
- [ ] Sonarr-Suche, Sonarr-Herz-Übergabe, Sonarr-Banner und Sonarr-Benachrichtigungen bleiben funktionsfähig.
- [ ] Filme, Serien, MDBList-Bereiche, gemischte Listen, Gateway-Ports und bestehende Einstellungen funktionieren unverändert.

## 6.0.1 – Ursprüngliche Lidarr-Integration


### Paket, Version und Migration
- [ ] Plugin-Assembly wird als `6.0.1.0` geladen; Produkt-/Paketversion ist `6.0.1`.
- [ ] Channel-DataVersion 71 aktualisiert die vorhandenen Kanal-/Hilfeeinträge.
- [ ] Upgrade von 6.0 erhält Radarr-, Sonarr-, MDBList-, Gateway- und Benachrichtigungseinstellungen sowie den bestehenden Benachrichtigungsverlauf.
- [ ] Gespeicherte Radarr-/Sonarr-/MDBList-/Emby-API-Keys bleiben maskiert erhalten; Lidarr-API-Key kann gespeichert, beibehalten und gezielt gelöscht werden.

### Lidarr-Einstellungen
- [ ] Lidarr-URL und API-Key können eingetragen und gespeichert werden.
- [ ] Qualitätsprofile werden beim Öffnen der Plugin-Einstellungen aus Lidarr geladen und sind als Menü auswählbar.
- [ ] Root Folders werden beim Öffnen der Plugin-Einstellungen aus Lidarr geladen und sind als Menü auswählbar.
- [ ] Nach Löschen des Lidarr-API-Keys ist der Schlüssel nach dem Speichern leer; URL und Profilwerte werden nicht ungewollt gelöscht.
- [ ] Bei nicht erreichbarem Lidarr brechen Plugin-Einstellungsseite und übrige SMD-Funktionen nicht ab.

### Musik-Navigation und Sortiertitel-Suche
- [ ] SMD-Hauptseite enthält die Kachel **Musik**.
- [ ] Musik enthält bei eingerichteter Lidarr-Verbindung genau eine Unterkachel **Lidarr-Suche**; es gibt keine Musiklisten, keine MDBList-Musikkachel und keine Album-/Song-Unterkacheln.
- [ ] Der Sortierungstitel der Kachel löst – analog zu Radarr – die Lidarr-Künstlersuche aus.
- [ ] Die Treffer erscheinen ausschließlich in **Musik → Lidarr-Suche**; eine neue Suche ersetzt die vorherige Ergebnisliste.
- [ ] Musik-Suche arbeitet unabhängig von Emby-Musikbibliotheksbestand und erzeugt keine E+L-Kombination.

### Kennzeichen und Künstlerübergabe
- [ ] Bereits in Lidarr vorhandene Künstler zeigen gelbes **L**.
- [ ] Noch nicht in Lidarr vorhandene Künstler zeigen gelbes **NEU**.
- [ ] L und NEU verwenden dieselbe horizontale Bannerform, Position und Arial-Bold-Schrift wie die Radarr-Banner.
- [ ] Bei Fehlern der Lidarr-Bestandsabfrage werden keine falschen L/NEU-Statusbanner ausgegeben; stattdessen erscheint ein verständlicher Hinweis.
- [ ] Herz-Favorit bei einem noch nicht vorhandenen Künstler übergibt den vollständigen Künstler an Lidarr.
- [ ] Bereits in Lidarr vorhandene Künstler werden nicht erneut hinzugefügt.
- [ ] Kein Album- oder Songobjekt wird separat an Lidarr übergeben.
- [ ] Globale Suche allein löst keine Künstlerübergabe aus; Herz-Favorit ist die einzige Übergabeaktion.
- [ ] Die globale Suche fragt aktivierte Provider parallel ab; Emby-Treffer bleiben native Emby-Ergebnisse, Lidarr-Ergebnisse tragen ausschließlich L oder NEU.

### Lidarr-Benachrichtigungen
- [ ] Erfolgreiche Herz-Übergabe erzeugt **Künstler hinzugefügt**.
- [ ] Ein von Lidarr bestätigter Download-/Importstart erzeugt genau einmal **Download läuft**.
- [ ] Nach erfolgreichem Import und leerer Queue-Ruhephase erzeugt genau einmal **Download abgeschlossen**.
- [ ] Benachrichtigungen werden auch ausgelöst, wenn die Suchanfrage zuvor über die Sortiertitel-Suche der Musik-Kachel ausgeführt wurde.
- [ ] Die drei Lidarr-Ereignisse nutzen die bestehende zentrale Benachrichtigungskachel und die gemeinsame 20-Einträge-Historie.
- [ ] Direkt in Lidarr angelegte Künstler werden nicht als SMD-eigene Aufträge überwacht.
- [ ] Fehlerfälle werden im Serverlog festgehalten und erzeugen keine zusätzliche vierte Lidarr-Benachrichtigungskategorie.

### Hilfe und bestehende Funktionen
- [ ] Unter **Über Smart Media Discovery** gibt es die zusätzliche Hilfe-Kachel **Musik** mit eingebettetem Cover und Anleitung.
- [ ] Die Hilfe **Einstellungen** beschreibt Lidarr-URL/API-Key, Qualitätsprofil, Root Folder und API-Key-Löschfunktion.
- [ ] Die Hilfen **Globale Suche** und **Benachrichtigungen** beschreiben Lidarr korrekt.
- [ ] Radarr-Suche, Radarr-Herz-Übergabe, Radarr-Banner und Radarr-Benachrichtigungen bleiben unverändert.
- [ ] Sonarr-Suche, Sonarr-Herz-Übergabe, Sonarr-Banner und Sonarr-Benachrichtigungen bleiben unverändert.
- [ ] Filme, Serien, MDBList-Bereiche, gemischte Listen, Gateway-Ports und bestehende Einstellungen funktionieren unverändert.

## 6.0 – Abnahme des bestätigten 5.0.2-Funktionsstands

SMD 6.0 ist funktional identisch mit dem bereits bestätigten Stand 5.0.2; dieser Abschnitt dient der Versions-/Installationsabnahme.

- [ ] Film mit `E+R`: oranges Banner.
- [ ] Serie mit `E+S`: grünes Banner.
- [ ] Neuer Film mit `NEU`: oranges Banner.
- [ ] Neue Serie mit `NEU`: grünes Banner.
- [ ] Die Farben stimmen in gemischten, reinen Film- und reinen Serienlisten überein.
- [ ] Bannergröße, Textgröße, Schrift, Position und Abstände entsprechen unverändert 5.0.1.
- [ ] Benachrichtigungsfarben und Benachrichtigungsbanner sind unverändert.
- [ ] Globale Suche, Herz-Übergabe, Bestandsabgleich und Benachrichtigungsabläufe bleiben unverändert.

## 5.0.1 – Gemeinsame MDBList-Rubrik

### Paket und Navigation
- [ ] Plugin-Assembly wird als `6.0.0.0` geladen.
- [ ] Hauptseite enthält zusätzlich die Kachel **Filme + Serien**.
- [ ] Die vorhandenen Hauptkacheln **Filme**, **Serien**, **Benachrichtigungen** und **Über Smart Media Discovery** bleiben erhalten.
- [ ] Die Hilfe enthält zusätzlich den Eintrag **Filme + Serien** mit Cover und Anleitung.
- [ ] Die Hilfe unter **Einstellungen** beschreibt das neue Feld **MDBList – Filme + Serien**; bestehende Film-/Serienfelder bleiben unverändert.

### Listenformen und Reihenfolge
- [ ] Eine reine MDBList-Filmliste wird in **Filme + Serien** angezeigt.
- [ ] Eine reine MDBList-Serienliste wird in **Filme + Serien** angezeigt.
- [ ] Eine gemischte Liste zeigt Film- und Serieneinträge in der von MDBList vorgegebenen Reihenfolge.
- [ ] Eine Liste mit alternierender Reihenfolge (Film, Serie, Film, Serie) bleibt nach dem Abruf in dieser Reihenfolge.
- [ ] Mehr als 100 Einträge werden beim Blättern ohne Duplikate oder Lücken angezeigt.
- [ ] Mehrere Listen können konfiguriert werden; gleiche URLs werden nicht doppelt aufgeführt.
- [ ] Ein fehlender API-Key beziehungsweise eine ungültige Liste erzeugt eine verständliche Hinweiskachel, keinen Kanalabsturz.

### Vorhandene Medienlogik wird wiederverwendet
- [ ] Film aus gemischter Liste wird über `CreateMovieItem()` ausgegeben und zeigt dieselben Statuscover/Kennzeichen wie eine bestehende Film-MDBList.
- [ ] Filmkennzeichen E, R und E+R entsprechen dem Bestand in Emby und Radarr.
- [ ] Herz-Favorit bei einem Film verwendet die bestehende Radarr-Übergabe; vorhandene Filme werden nicht doppelt übergeben.
- [ ] Serie aus gemischter Liste wird über `CreateSeriesItem()` ausgegeben und zeigt dieselben Statuscover/Kennzeichen wie eine bestehende Serien-MDBList.
- [ ] Serienkennzeichen E, S und E+S entsprechen dem Bestand in Emby und Sonarr.
- [ ] Herz-Favorit bei einer Serie verwendet die bestehende Sonarr-Übergabe; vorhandene Serien werden nicht doppelt übergeben.
- [ ] Die Cover-Banner und die Anzeige von E+R/E+S sehen so aus wie in den bestehenden Rubriken.

### Isolation und Regression
- [ ] URLs in **MDBList-Filmlisten** und **MDBList-Serienlisten** bleiben unverändert.
- [ ] Vorhandene Film- und Serienlisten bleiben in ihren bisherigen Rubriken sichtbar.
- [ ] Globale Suche funktioniert unverändert und findet weiterhin Filme sowie Serien.
- [ ] Radarr-Suche in Filme und Sonarr-Suche in Serien bleiben unverändert.
- [ ] Benachrichtigungen erscheinen weiterhin ausschließlich in der vorhandenen zentralen Benachrichtigungskachel.
- [ ] Der neue Listen-Cache beeinflusst weder den Film- noch den Serienlisten-Cache.
- [ ] Ein Update vom vorherigen Release auf 6.0 übernimmt die bestehende Plugin-Konfiguration ohne Verlust vorhandener Werte.
- [ ] Uninstall/Rollback stellt vorherige Plugin-/Gateway-Dateien und Konfiguration wieder her.

---

# Ältere Regressionstestfälle aus dem vorherigen Stand

## Vorheriger Stand – Bestands- und Benachrichtigungstests

### Build und Installation
- [ ] Plugin-Assembly wird als `5.0.0.0` gebaut.
- [ ] Gateway wird für Windows x64 veröffentlicht und im Programmdatenverzeichnis installiert.
- [ ] Installer sichert Plugin, Gateway, native Abhängigkeiten und `system.xml`.
- [ ] Upgrade von 4.1.8 erhält Konfiguration, API-Keys, Benachrichtigungshistorie und Trackingdaten.
- [ ] Installationsabbruch stellt den vorherigen Zustand wieder her.
- [ ] Uninstall stellt die vorherige Portkonfiguration wieder her, sofern die Migrationsinformationen und der aktuelle Zustand zusammenpassen.

### Über Smart Media Discovery
- [ ] Hauptseite enthält unverändert Filme, Serien, Benachrichtigungen und Über Smart Media Discovery.
- [ ] Unter Über Smart Media Discovery erscheinen genau sieben Einträge: Einstellungen, Filme, Serien, Globale Suche, Benachrichtigungen, Technische Hinweise und Datenquellen.
- [ ] Jeder Eintrag öffnet die vollständige Anleitung im Emby-Detailbereich; kein Eintrag wird als abspielbarer Film gestartet.
- [ ] Hilfeeinträge werden als `ChannelMediaType.Photo` ohne `ContentType.Movie` bereitgestellt; Emby führt keine TMDb-Suche nach den Anleitungstiteln aus.
- [ ] Alle sieben lokalen Hilfe-Cover erscheinen ohne Film-/Serienmetadaten und ohne Schauspielerbilder.
- [ ] Beim ersten 5.0-Fixstart wird durch Channel-DataVersion 67 der zuvor gecachte Movie-Hilfebestand verworfen.
- [ ] Datenquellen zeigt IMDb, Wikidata, Trakt, MDBList, Emby, Radarr, Sonarr sowie Projekttransparenz.
- [ ] Technische Hinweise enthalten die API-Key-Schrittfolgen für Radarr, Sonarr und den optionalen Emby-Pop-up-Zugriff; die Querverweise aus Einstellungen und Benachrichtigungen stimmen.
- [ ] Keine alten „4.1.8“-Hinweise oder überholten „Datenquellen und Hinweise“-Texte werden im neuen Hilfe-Bereich angezeigt.

### Einstellungen und optionale Pop-ups
- [ ] Plugin-Editor-Titel zeigt „Filme & Serien“.
- [ ] Gespeicherte API-Keys bleiben bei einem normalen Speichern maskiert erhalten.
- [ ] Ohne Emby-API-Key werden keine Emby-Pop-ups versendet; Verlauf und Monitoring funktionieren weiter.
- [ ] Mit API-Key und aktivierter Option werden Pop-ups nur an den erkannten Ursprungsclient versucht.
- [ ] Ohne `DisplayMessage`-Unterstützung bleibt der Verlaufseintrag trotzdem vorhanden.

### Benutzerfunktionen aus 4.1.8
- [ ] Film- und Serienkacheln sowie MDBList, IMDb/Wikidata und optional Trakt funktionieren.
- [ ] Radarr- und Sonarr-Bestandskennzeichen E/R/S/E+R/E+S/NEU und Fragezeichen-Zustände sind plausibel.
- [ ] Radarr- und Sonarr-Suche über Sortierungstitel funktioniert; eine neue Suche ersetzt den vorherigen Suchstand.
- [ ] Globale Suche triggert Radarr und Sonarr parallel; Bibliotheks-/Ordnersuchen bleiben unverändert.
- [ ] Suchergebnisse werden getrennt in Radarr-Suche und Sonarr-Suche dargestellt.
- [ ] Film- und Serienübergabe per Herz-Favorit prüft vorher den vorhandenen Emby-/Radarr-/Sonarr-Bestand.
- [ ] Sonarr-Übergabe umfasst die komplette Serie; keine Staffel-/Episodenauswahl in SMD.
- [ ] Benachrichtigungshistorie speichert maximal 20 Einträge dauerhaft.
- [ ] Radarr-Queue-/Importstatus und Sonarr-Gesamtserienstatus werden weiter korrekt aktualisiert.
- [ ] Radarr-/Sonarr-Banner und Statuscover entsprechen weiterhin dem Stil aus 4.1.8.

## 4.1.8 – bestehende technische Regressionstests


## 4.1.8 – Einheitliche Cover und Live-Bestandsstatus

- [ ] Radarr-Benachrichtigung mit hochauflösendem Poster prüfen; Bannerproportionen bleiben wie zuvor.
- [ ] Sonarr-Benachrichtigung mit 200×300-Poster prüfen; Bannerhöhe und Schriftgröße entsprechen proportional dem Radarr-Banner.
- [ ] Bestehende Filme und Serien aus unterschiedlichen MDBList-Listen öffnen; durch Enhancer-Version v16 werden alle bisherigen Covercacheversionen neu aufgebaut.
- [ ] Ein Film mit aktuellem Status E+R darf nach vorherigem E-Status kein altes E-Banner mehr zeigen.
- [ ] Statusberechnung für SMD-Items ohne Item-ID-Registry-Treffer über TMDb-/IMDb-/TVDB-ID beziehungsweise Titel/Jahr prüfen.


## 1. Build und Installation

- [ ] Plugin-Assembly `4.1.8.0` und Gateway `0.9.0` auf PC1 bauen und veröffentlichen.
- [ ] Installer sichert vorhandene Plugin-/Gateway-Dateien und erstellt Rollback-Dateien.
- [ ] Emby lädt `SmartMediaDiscovery.ChannelPoC.dll`, Version `4.1.8.0`.
- [ ] Bestehende Konfiguration, API-Keys, Sonarr-/Radarr-Tracking und Historieneinträge bleiben lesbar.
- [ ] Gateway startet auf Client-Port `8096` und Backend-Port `8097`.

## 2. Sonarr-Status und Abschluss

- [ ] Suchbefehl aktiv, noch keine Queue: Kachel zeigt „Suche läuft“.
- [ ] Queue enthält aktive Downloadvorgänge: Kachel zeigt „Downloads laufen“.
- [ ] Queue enthält `importPending` oder `importing`: Kachel zeigt die passende Importphase.
- [ ] `importBlocked` und aktuelle Downloadfehler werden nicht als erfolgreicher Import gezählt.
- [ ] 2/3 importiert und eine aktive Ziel-Queue: Auftrag bleibt offen und zeigt den korrekten Zwischenstand.
- [ ] 3/3 Ziel-Episoden melden `hasFile=true`, keine Ziel-Queue vorhanden: Auftrag wechselt unmittelbar auf „Alle geladen“; keine zusätzliche 60-Sekunden-Wartephase.
- [ ] Queue-Einträge für Episoden außerhalb des SMD-Zielepisodensatzes halten den Auftrag nicht auf „Downloads laufen“.
- [ ] Teilimport mit leerer Queue durchläuft weiterhin die 60-Sekunden-Ruhephase und wird danach passend als teilweise geladen/Ergebnis prüfen abgeschlossen.
- [ ] Suche ohne Treffer wird erst nach abgeschlossener Suche und leerer Queue als „Kein Release gefunden“ ausgewiesen.
- [ ] Ein in Sonarr gelöschter Serienauftrag (HTTP 404) wird als „Nicht in Sonarr“ abgeschlossen.
- [ ] Poll-Status, Bannerlabel, Kacheltext und Zähler stimmen überein.

## 3. Radarr-Suchbefehle und Tracking

- [ ] `MoviesSearch` und `MovieSearch` werden erkannt.
- [ ] `body.movieIds` und `body.movieId` werden erkannt.
- [ ] Ein Suchbefehl vor dem Zeitfenster des aktuellen SMD-Auftrags wird nicht als aktueller Befehl akzeptiert.
- [ ] Diagnose `SMD-RADARR-COMMAND-TRACE` zeigt die verfügbaren Suchbefehle mit ID, Status, Ergebnis, Zeitstempel und Movie-IDs.
- [ ] History-Diagnose zeigt `EventType`, Datum, Download-ID und `Accepted`.
- [ ] Alte oder undatierte History-Einträge vor dem aktuellen Request werden verbraucht, aber nicht als Grab/Import für den neuen Auftrag gewertet.
- [ ] Dieselbe Radarr-Film-ID nach einem vorherigen abgeschlossenen Auftrag erneut hinzufügen: RequestedUtc, History-ID, Queuezustand, Fehlerzähler, Suchbefehl und Completion-Flags werden zurückgesetzt.
- [ ] Ein nicht zuordenbarer Suchbefehl bleibt nicht unbegrenzt im Zustand „Suche“: nach zehn Minuten wird „Suchstatus prüfen“ ausgegeben.
- [ ] Ein terminaler Suchbefehl mit unklarem Ergebnis wird nicht fälschlich als „Kein Release gefunden“ bewertet.

## 4. Radarr-Queue und Import

- [ ] Queuezustand `queued`/`delay` zeigt „Download wartet“.
- [ ] Queuezustand `downloading` zeigt „Downloads laufen“.
- [ ] Queuezustand `importPending`/`importing` zeigt „Import wartet“/„Import läuft“.
- [ ] Queuezustand `paused`/`importBlocked` zeigt einen Warnstatus.
- [ ] Mehrere Queuepositionen desselben Films erzeugen pro Poll nur eine aggregierte Phase und keine abwechselnden Statuskacheln.
- [ ] Unveränderter Queuezustand erzeugt keine neue Historienkachel und kein Popup pro Poll.
- [ ] Nach leerer Queue bestätigt Radarr `hasFile=true`: Status wird „Download importiert“ und Tracking abgeschlossen.
- [ ] Queue wird nach Download-/Grab-Aktivität leer, `hasFile=false`: 60 Sekunden Ruhe abwarten; danach „Import nicht bestätigt“ oder bei bestätigtem Fehler „Download fehlgeschlagen“.
- [ ] Eine pausierte Queue wird als „Download pausiert“ abgeschlossen; `importBlocked` bleibt „Import blockiert“ und wird nicht fälschlich als Downloadfehler bezeichnet.
- [ ] Neuer Queue-Eintrag während der Ruhephase setzt die Queue-Ruhezeit zurück.
- [ ] Keine Treffer werden nur bei abgeschlossenem, eindeutig erfolgreichem Suchbefehl ohne Releaseaktivität als „Kein Release gefunden“ ausgewiesen.

## 5. Benachrichtigungscover und Cache

- [ ] Jede Benachrichtigungsrevision erhält eine neue `ChannelItemInfo.Id` mit Datensatz-ID und Revisions-Ticks.
- [ ] `SmdNotificationId` und `SmdNotificationRevision` stehen in den Provider-IDs der Channel-Kachel.
- [ ] Ein Statuswechsel erzeugt eine neue Emby-Item-ID und damit eine neue Bildadresse.
- [ ] `Supports`, `EnhanceImageAsync` und `Banner erfolgreich gerendert` sind anhand derselben Revision korrelierbar.
- [ ] Emby Web und Android fordern nach Statusänderung die neue Bildadresse an und zeigen das neue Cover.
- [ ] Radarr- und Sonarr-Benachrichtigungen haben bei gleicher Posteransicht dieselben relativen Banner-/Schriftproportionen.
- [ ] Bei einem 200×300-Sonarr-Poster ist das Banner proportional kleiner; ein 1523×2285-Radarr-Poster behält seine bisherige Darstellung.
- [ ] Film- und Seriencover verwenden denselben horizontalen Bannerstil. Der Cache-Key `SMD-cover-banner-v16` erzwingt die Neuerstellung alter Coverbilder.
- [ ] Bei einem alten MDBList-Channel-Objekt mit gespeichertem `SmdPresence=E` wird nach dem Live-Abgleich der aktuelle Status angezeigt (z. B. E+R statt E).
- [ ] Wenn für ein SMD-Objekt noch kein aktueller Snapshot vorliegt, wird kein möglicherweise veralteter gespeicherter E-Status als Ersatz eingeblendet.
- [ ] Falls ein alter Status überschrieben wird, enthält das Log `SMD-PRESENCE LIVE-REPAIR` mit gespeichertem und aktuellem Status.

## 6. Bestehende Funktionen / Regression

- [ ] Globale Emby-Suche ergänzt Radarr-/Sonarr-Treffer; Emby-Bibliothekstreffer bleiben unverändert.
- [ ] Radarr-/Sonarr-Suchkacheln, MDBList, Wikidata und Trakt funktionieren.
- [ ] Bestandsabgleich gegen Emby und Radarr/Sonarr bleibt korrekt.
- [ ] Gerätebezogene Popup-Zustellung bleibt erhalten; stille Queuefortschrittswechsel erzeugen keine Popup-Flut.
- [ ] Benachrichtigungshistorie bleibt auf exakt maximal 20 Einträge begrenzt; beim 21. Eintrag verschwindet der älteste Datensatz.
- [ ] Uninstall/Rollback stellt vorherige Plugin-/Gateway-Dateien und Konfiguration wieder her.

## 6a. Benachrichtigungsaufbewahrung und Emby-Datenbank

- [ ] Beim ersten 4.1.7-Start werden 4.1.6-Legacy-Channel-Objekte ohne `SmdNotificationId` entfernt und anschließend neu aufgebaut.
- [ ] `SmdNotificationEvent=1` ist die einzige Auswahlbedingung für die SMD-spezifische Bereinigung.
- [ ] Nur Channel-Items ohne passende aktuelle Datensatz-ID/Revisionskombination werden entfernt.
- [ ] `DeleteFromExternalProvider=false` und `DeleteFileLocation=false` sind beim lokalen Löschen gesetzt.
- [ ] Eine Bereinigung beeinflusst keine Radarr-/Sonarr-Serien, Filme, Queue-Einträge oder aktiven Tracking-Datensätze.
- [ ] Bei 21 oder mehr Einträgen bleiben die 20 neuesten erhalten; alte Emby-Channel-Objekte sind ebenfalls entfernt.

## 7. Erwartete PC1-Logmarker

- `SMD-SONARR-NOTIFY-POLL: Vollständiger Import erkannt; 60-Sekunden-Ruhephase übersprungen`
- `SMD-RADARR-COMMAND-TRACE`
- `SMD-RADARR-HISTORY-TRACE`
- `SMD-RADARR-NOTIFY: Downloadabschluss über aktuellen Radarr-Bestand bestätigt`
- `SMD-RADARR-NOTIFY: Queue-Ruhephase ohne bestätigten Import abgeschlossen`
- `SMD-NOTIFY-CLEANUP: Emby-Channel-Cache abgeglichen`
- `SMD-IMAGE-ENHANCER: Benachrichtigungs-Cacheversion ausgewertet`
- `SMD-IMAGE-ENHANCER: Supports für Benachrichtigung`
- `SMD-IMAGE-ENHANCER: EnhanceImageAsync aufgerufen`
- `SMD-IMAGE-ENHANCER: Banner erfolgreich gerendert`


### Build-Fix 1 – historischer, verworfener Versuch
- Build-Fix 1 nicht installieren: Er hatte nach Entfernung von `IsFallbackImage` noch die ebenfalls nicht unterstützte `HasImage`-Response-Eigenschaft.

### Build-Fix 2 – offizielle DynamicImageResponse-API
- `Build-And-Install.ps1` unter Windows PowerShell 5.1 ausführen.
- Sicherstellen, dass die `DynamicImageResponse` ausschließlich mit `Format` und `Stream` initialisiert wird.
- Sicherstellen, dass der dynamische Fallback-Provider bei einem vorhandenen Primary-Bild nicht unterstützt wird und `GetImage()` dann null zurückgibt.
- Einen Eintrag ohne Primary-Bild aufrufen: Die neutrale Ersatzgrafik muss angezeigt und vom vorhandenen Statusbanner überlagert werden.
- Einen Eintrag mit echtem Cover aufrufen: Das echte Cover muss erhalten bleiben; die Ersatzgrafik darf es nicht ersetzen.


## Nicht vorgesehener Test

- Der künstliche Test mit einer absichtlich beschädigten Installationsdatei wird auf ausdrücklichen Wunsch nicht durchgeführt. Die normale Reparaturfunktion wurde bereits erfolgreich ausgeführt; ein absichtlich herbeigeführter Schaden ist nicht Teil dieser Abnahmerunde.
