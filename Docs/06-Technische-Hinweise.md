# SMD – Anleitung 6: Technische Hinweise

## 1. Zweck und Komponenten

Smart Media Discovery besteht aus dem Emby-Plugin und dem eigenständigen SMD Search Gateway. Das Plugin stellt die SMD-Kanäle, Listen, Bestandskennzeichen, Übergaben und den Benachrichtigungsverlauf bereit. Der Gateway erweitert die globale Emby-Suche.

Der Gateway wird vom Plugin während der Emby-Laufzeit gestartet und beim Beenden von Emby wieder beendet. Er läuft als eigener Prozess, damit seine ASP.NET-Core-/YARP-Abhängigkeiten nicht in den Emby-Plugin-Ladekontext gelangen.

## 2. Systemvoraussetzungen

SMD 7.0.0.12 ist für Emby Server 4.10.x unter Windows 64 Bit ausgelegt. Für den direkten Entwickler-Build über `Build-And-Install.ps1` und die Release-Erstellung wird Windows x64 sowie .NET SDK 10 oder neuer benötigt.

Das Quell-ZIP enthält keine vorgebaute Plugin-DLL, Gateway-EXE oder Setup-EXE. Das eigenständige SMD Setup 0.4.1 ist als Quellprojekt enthalten und wird separat mit `Build-Setup.ps1` erstellt. Die Setup-Anwendung ist self-contained und benötigt beim Anwender weder .NET SDK noch zusätzliche .NET-Runtime oder PowerShell. Sie bietet Installieren, Aktualisieren, Reparieren und Deinstallieren. Produkt-/Paket- und Plugin-Assemblyversion lauten 7.0.0.12.

## 3. API-Schlüssel beschaffen

Radarr, Sonarr und optional Emby verwenden eigene API-Schlüssel. Jeder Dienst benötigt seinen eigenen Schlüssel. Der Radarr-Schlüssel funktioniert nicht in Sonarr und umgekehrt.

Die Schlüssel werden in SMD unter **Plugins → Smart Media Discovery** in die jeweils vorgesehenen Felder eingetragen. Nach dem Einfügen die SMD-Einstellungen speichern.

### 3.1 Radarr-API-Key

1. Die Radarr-Weboberfläche im Browser öffnen. Bei der Standardinstallation lautet die Adresse beispielsweise `http://<Server-IP>:7878`.
2. **Settings** öffnen.
3. **General** auswählen.
4. Zum Abschnitt **Security** scrollen. Falls dieser Abschnitt nicht sichtbar ist, oben in den erweiterten Einstellungsmodus wechseln, sofern die verwendete Radarr-Oberfläche diese Umschaltung anbietet.
5. Den Wert aus dem Feld **API Key** vollständig kopieren.
6. In Emby zu **Dashboard → Plugins → Smart Media Discovery** wechseln.
7. Den Schlüssel in **Radarr-API-Key** einfügen und die Einstellungen speichern.

Der Schlüssel ist ein Zugangstoken für die Radarr-API. Behandle ihn wie ein Passwort und veröffentliche ihn nicht in Screenshots, Protokollen oder Chats. Wird der Schlüssel in Radarr neu erzeugt, muss der neue Wert auch in SMD eingetragen werden; der bisherige Schlüssel funktioniert danach nicht mehr.

### 3.2 Sonarr-API-Key

1. Die Sonarr-Weboberfläche im Browser öffnen. Bei der Standardinstallation lautet die Adresse beispielsweise `http://<Server-IP>:8989`.
2. **Settings** öffnen.
3. **General** auswählen.
4. Zum Abschnitt **Security** scrollen. Falls dieser Abschnitt nicht sichtbar ist, oben in den erweiterten Einstellungsmodus wechseln, sofern die verwendete Sonarr-Oberfläche diese Umschaltung anbietet.
5. Den Wert aus dem Feld **API Key** vollständig kopieren.
6. In Emby zu **Dashboard → Plugins → Smart Media Discovery** wechseln.
7. Den Schlüssel in **Sonarr-API-Key** einfügen und die Einstellungen speichern.

Auch der Sonarr-Schlüssel ist wie ein Passwort zu behandeln. Wird er neu erzeugt, muss der neue Schlüssel in SMD eingetragen werden.

### 3.3 Optionaler Emby-API-Key für Client-Pop-ups

Ein Emby-API-Key ist nur notwendig, wenn SMD zusätzlich Pop-up-Meldungen an Emby-Clients senden soll. Wer ausschließlich den internen Benachrichtigungsverlauf von SMD verwenden möchte, lässt das API-Key-Feld in den SMD-Einstellungen leer.

1. Das Emby-Server-Dashboard mit einem Administratorkonto öffnen.
2. Im linken Menü den Bereich **Erweitert / Advanced** öffnen.
3. Je nach Dashboard-Ansicht **API Keys** auswählen beziehungsweise im Bereich **Security** die API-Schlüsselverwaltung öffnen.
4. **Add** beziehungsweise **New API Key** auswählen.
5. Als Namen beispielsweise `Smart Media Discovery – Clientbenachrichtigungen` eintragen.
6. Den neuen Schlüssel erstellen und vollständig kopieren.
7. In Emby zu **Dashboard → Plugins → Smart Media Discovery** wechseln.
8. Den Schlüssel in **Emby-API-Key für Clientbenachrichtigungen** einfügen und die Einstellungen speichern. Die Option **Emby-Clientbenachrichtigungen aktivieren** muss ebenfalls eingeschaltet sein.

Der Emby-Schlüssel ist ebenfalls vertraulich zu behandeln. Er sollte nur für SMD angelegt werden, damit er unabhängig von anderen Integrationen widerrufen werden kann. Wird die Pop-up-Funktion später nicht mehr benötigt, kann der Schlüssel in Emby unter der API-Schlüsselverwaltung widerrufen und aus SMD gelöscht werden. Der interne Benachrichtigungsverlauf bleibt auch ohne diesen Schlüssel erhalten.

## 3.4 Lidarr-API-Key

1. Lidarr im Browser öffnen.
2. **Settings → General** aufrufen.
3. Im Bereich **Security** den API-Key kopieren.
4. In Emby unter **Plugins → Smart Media Discovery** die Lidarr-URL und den API-Key eintragen.
5. Einstellungen speichern und erneut öffnen. Die verfügbaren Qualitätsprofile und Root Folders werden aus Lidarr geladen.

Der API-Key wird in SMD maskiert gespeichert. Zum Entfernen die Option **Gespeicherten Lidarr-API-Key löschen** aktivieren und speichern.

**Wichtig:** API-Schlüssel niemals in öffentliche Screenshots, Forenbeiträge oder ungeschützte Protokolle kopieren. Die gespeicherten Schlüssel werden in der SMD-Einstellungsseite maskiert dargestellt; diese Maskierung ist kein Nachweis einer verschlüsselten Speicherung.

Offizielle Hinweise:
- Radarr: https://wiki.servarr.com/radarr/settings
- Sonarr: https://wiki.servarr.com/sonarr/settings
- Emby: https://betadev.emby.media/doc/restapi/API-Key-Authentication.html

## 4. Installation und Aktualisierung

1. Vollständige Sicherung des Emby-Programmdatenverzeichnisses erstellen und das Paket vollständig entpacken.
2. Emby vollständig beenden. Das Installationsskript bricht ab, solange `EmbyServer` noch läuft.
3. PowerShell im entpackten Paketordner öffnen.
4. Paketdateien und Windows-PowerShell-5.1-Kodierung prüfen:

```powershell
Set-ExecutionPolicy -Scope Process Bypass -Force; .\Test-SMD.ps1
```

5. Die vollständige aktuelle Test-Suite über die zentrale BAT-Datei ausführen:

```powershell
.\01_Test.bat
```

Die BAT-Datei startet ausschließlich `Test-SMD.ps1`. Die zentrale Datei prüft Versionen, Paket, Emby-Integration, MDBList-/Sprachverhalten und Setup. Mit `-Build` werden Plugin, Gateway und Setup kompiliert; mit `-Live` werden die Gateway-Health- und Artwork-Endpunkte geprüft. Neue Versionsnummern benötigen weder neue Testdateien noch eine Anpassung an der BAT-Datei.

6. Build und Installation starten:

```powershell
Set-ExecutionPolicy -Scope Process Bypass -Force; .\Build-And-Install.ps1
```

Der Installer erkennt den bisherigen lokalen Emby-HTTP-Port aus `system.xml`, prüft ihn und sucht einen freien separaten Backend-Port. Bei einer vorhandenen SMD-Portmigration übernimmt er das bisherige Portpaar aus `SmartMediaDiscovery\PortMigration.json`. Die aktive Zuordnung wird in `SmartMediaDiscovery\gateway-ports.json` gespeichert. Bestehende Plugin-, Gateway- und native Dateien werden vor dem Austausch gesichert; bei einem Installationsfehler versucht das Skript, Dateien und Portkonfiguration zurückzusetzen.

7. Emby starten und im Serverprotokoll prüfen, dass `SmartMediaDiscovery.ChannelPoC`, Version `7.0.0.12`, geladen wurde. Die Gateway-Startmeldung muss `ClientPort` und `EmbyBackendPort` mit den zuvor ermittelten Werten enthalten.
8. Die Live-Prüfung der Gateway-Health und aller 20 Artwork-Endpunkte ausführen:

```powershell
Set-ExecutionPolicy -Scope Process Bypass -Force; .\Test-SMD.ps1 -Live
```

9. Die UI- und Funktionsabnahme anhand von `REGRESSION-TESTS.md` durchführen.

## 5. Gateway und variable Ports

SMD trennt den für Clients erreichbaren Gateway-Port vom internen Emby-Backend-Port. Die Ports werden nicht länger als festes Paar `8096/8097` vorausgesetzt.

| Port | Ermittlung | Verwendung |
|---|---|---|
| Gateway-Client-Port | bisheriger lokaler `HttpServerPortNumber` von Emby | LAN-/Remote-Zugang der Emby-Clients über den Gateway |
| internes Emby-Backend | automatisch ermittelter freier TCP-Port, bevorzugt ab `8097` | Gateway-Weiterleitung zu Emby und lokale SMD-Endpunkte |
| `PublicPort` | bestehende Emby-Konfiguration | bleibt unverändert |
| HTTPS-Port (üblicher Standard `8920`) | bestehende Emby-Konfiguration | wird durch SMD nicht umgestellt |

### Erstinstallation

Bei einer neuen Installation liest SMD Embys bisherigen `HttpServerPortNumber` aus `config\system.xml`. Dieser Port wird der Gateway-Client-Port. Für Emby selbst wird ein anderer, derzeit freier TCP-Port gewählt. Der in `system.xml` konfigurierte lokale `HttpsPortNumber` wird bei der Auswahl ausgespart, auch wenn Emby während des Setups beendet ist. Beide Ports werden vor der Migration geprüft; identische, ungültige oder bereits belegte Ports führen zum Abbruch.

### Aktualisierung einer vorhandenen SMD-Installation

Bei einer vorhandenen `PortMigration.json` werden `GatewayClientPort` und `TargetHttpServerPortNumber` weiterverwendet. Bei älteren Migrationsdateien ohne `GatewayClientPort` wird `PreviousHttpServerPortNumber` als Client-Port verwendet. Deshalb bleibt eine bestehende 7.0.0.1-Installation mit `8096/8097` bei diesem Portpaar. Der Installer ändert die Zuordnung nicht bei jedem Update.

### Router, Firewall und externe Ports

Die Windows-Firewall erlaubt eingehend TCP auf dem Gateway-Client-Port und blockiert direkte eingehende Verbindungen auf dem internen Backend-Port. Die Regeln werden mit den dynamisch ausgewählten Portnummern angelegt und beim Update idempotent geprüft. Der Backend-Port darf nicht im Router oder per IPv6 direkt freigegeben werden.

`PublicPort` wird durch diese Migration nicht geändert. Falls der öffentliche HTTP-Port im Router von Embys lokalem bisherigen HTTP-Port abweicht, muss die Portweiterleitung den öffentlichen Port auf den lokalen Gateway-Client-Port der Emby-Maschine übersetzen. Die vom Internet erreichbare Adresse muss weiterhin den von außen verwendeten öffentlichen Port enthalten. Die vorhandene HTTPS-Konfiguration und der HTTPS-Port bleiben unangetastet.

### Deinstallation und Rückbau

`Uninstall.ps1` liest das aktive Portpaar aus `gateway-ports.json` und/oder `PortMigration.json`, beendet das Gateway, stellt Embys ursprünglichen lokalen HTTP-Port sowie die vorherigen Proxy-/UPnP-Werte wieder her und entfernt die zugehörigen SMD-Firewallregeln. Die ursprüngliche `system.xml`-Sicherung bleibt als zusätzliche Rückfallebene erhalten. Gateway-Dateien werden bei der Deinstallation zunächst in einen Sicherungsordner verschoben.

### Radarr, Sonarr und Lidarr

Die Ports von Radarr, Sonarr und Lidarr sind von dieser Änderung nicht betroffen. Ihre vollständigen URLs einschließlich Port werden weiterhin separat in den jeweiligen SMD-Einstellungen konfiguriert.

## 6. Gateway-Diagnose

Die lokalen Gesundheits- und Statusendpunkte liegen auf dem dynamischen Gateway-Client-Port. Den aktuellen Wert findest du in `SmartMediaDiscovery\gateway-ports.json` unter `ClientPort`.

- Gesundheitsprüfung: `http://127.0.0.1:<ClientPort>/__smdgateway/health`
- Status: `http://127.0.0.1:<ClientPort>/__smdgateway/status`
- Emby-Artwork-Endpunkte: `http://127.0.0.1:<BackendPort>/emby/SMD/Artwork/{Asset}?v=611`

Der Status-Endpunkt ist lokal beschränkt. Er kann Suchbegriffe und Diagnoseinformationen enthalten; die Ausgabe daher nicht ungeprüft öffentlich weitergeben.

Gateway-Meldungen erscheinen im Emby-Serverprotokoll. Wichtige Marker beginnen mit `SMD-GATEWAY-PROCESS`, `SMD-GATEWAY-PORTS` oder `SMD-GATEWAY`. Bei Problemen zuerst die geladene `gateway-ports.json`, den Prozess, beide Ports und die Health-Prüfung kontrollieren.

## 7. Artwork und Kachelbilder

SMD 7.0.0.12 verwendet zwei bewusst getrennte Bildarten:

- **Festes SMD-Navigations-Artwork:** Die Hauptkacheln Filme, Serien, Filme + Serien, Musik und Benachrichtigungen sowie die Funktionskacheln Suche, MDB-Listen und Sonstige Listen erhalten dauerhaft zugeordnete SMD-Grafiken. Alle drei Suchkacheln (Radarr, Sonarr, Lidarr) verwenden dasselbe neutrale Motiv. Die MDB-Listen-Einstiegskacheln in Filme und Serien verwenden ebenfalls dasselbe Motiv. Die Hauptkacheln **Benachrichtigungen** und **Über Smart Media Discovery** verwenden seit 6.0.10 denselben oberen `SMART MEDIA DISCOVERY`-Banner wie die Filme-Kachel – mit identischer Größe, Position, Rundung, Typografie und identischem Abstand zum Kartenrand. Ihre Motive und unteren Banner bleiben erhalten. Die übrigen Haupt- und Hilfe-Kacheln sind unverändert.
- **Dynamische Inhaltsbilder:** Einzelne MDBList-Film-, Serien- und gemischte Filme-/Serienlisten erhalten kein festes SMD-Cover. Emby kann dort das Cover des ersten enthaltenen Eintrags anzeigen. Beim ersten Root-Aufruf entfernt SMD einmalig bereits gespeicherte virtuelle MDBList-Ordner mit den früheren `SmdArtwork`-Markierungen `mdblist-root` und `mdblist-list`; damit werden auch alte starre Primary-Bilder aus dem Emby-Kanalcache entfernt. Die einzelnen Film-, Serien-, Künstler- und Benachrichtigungseinträge behalten ihre echten Quellposter bzw. vorhandenen Emby-Primary-Bilder. Für Wikidata-Filme in „Neue Filme“, „Bekannte Filme“ und „Demnächst“, bei denen weder ein Wikidata-Plakat (P3383) noch ein echtes Emby-Primary-Bild existiert, liefert SMD stattdessen ausschließlich eine vollständig transparente Statusfläche. Der vorhandene ImageEnhancer zeichnet darauf das E/R/E+R/NEU-Statusbanner. Diese Fläche ist ausdrücklich kein Ersatzcover, SMD-Logo oder Szenenbild. Sobald ein echtes Primary-Bild verfügbar ist, wird dieses regulär verwendet.

Die festen PNG-Artworks und neutralen Ersatzbilder liegen als eingebettete Ressourcen in der Plugin-Assembly. Der lokale Endpunkt `/emby/SMD/Artwork/{Asset}` liefert nur eine feste Whitelist. Die URLs verwenden die Versionskennung `v=611`. Für den Statuscanvas- und Banner-Neuaufbau werden die Channel-DataVersion auf 87 und die ImageEnhancer-Cachekennung auf v22 angehoben. Die seit 6.0.10 eingeführten neuen Channel-Item-IDs für die beiden festen Artwork-Kacheln **Benachrichtigungen** und **Über Smart Media Discovery** sowie die bisherigen Folder-ID-Routing-Aliase bleiben erhalten. Die übrigen Filmquellen behalten den Metadatenmarker `v48`; MDBList-Filme verwenden Marker v4, MDBList-Serien `metadata-refresh-mdblist-series-v3` und Wikidata-Filme `metadata-refresh-wikidata-v1`.

## 8. Datenspeicherung

SMD nutzt das Emby-Programmdatenverzeichnis. Wichtige Pfade sind:

- `SmartMediaDiscovery\Notifications\notifications-v1.json` – dauerhafter Benachrichtigungsverlauf, maximal 20 Einträge.
- `SmartMediaDiscovery\SearchGateway\` – Gateway-EXE, Konfiguration und PID-Datei.
- `SmartMediaDiscovery\PortMigration.json` – Informationen zur Portmigration und zum Rückbau.
- `SmartMediaDiscovery\gateway-ports.json` – aktive Gateway-Client- und Backend-Ports, die von Plugin und Gateway gemeinsam verwendet werden.
- `config\system.xml` – Emby-Systemkonfiguration; wird bei der Portmigration gesichert.

Die API-Schlüssel liegen in der Emby-Plugin-Konfiguration. Die Oberfläche maskiert gespeicherte Schlüssel. Die Maskierung ist keine Aussage über eine Verschlüsselung der Datei. Das Programmdatenverzeichnis und Backups sind daher wie Zugangsdaten zu schützen.

## 9. Datensicherung

Vor Updates und insbesondere vor Deinstallation das Emby-Programmdatenverzeichnis sichern. Wichtig sind Plugin-Konfiguration, Verzeichnis `SmartMediaDiscovery`, `config\system.xml` und die Installer-Sicherungen. Für eine vollständige Emby-Wiederherstellung ist eine Sicherung des gesamten relevanten Programmdatenverzeichnisses sinnvoll.

## 10. Datenverkehr und Datenschutz

SMD läuft lokal auf dem Emby-Server, übermittelt aber für bestimmte Funktionen Daten an konfigurierte Dienste:

- globale Suchbegriffe an Radarr und Sonarr, sofern die Dienste aktiviert sind;
- MDBList-Listenabfragen an MDBList;
- optionale Trakt-Abfragen an Trakt;
- Bestandsabfragen an Emby, Radarr und Sonarr.

ChatGPT ist kein Bestandteil des laufenden Programms. SMD benötigt im Betrieb keine ChatGPT-Verbindung und enthält keine OpenAI-/ChatGPT-Laufzeitanbindung.

## 11. Deinstallation und Rückbau

Für die normale Deinstallation wird SMD Setup 0.4.1 empfohlen. Dort kann die SMD-Konfiguration standardmäßig behalten oder nach Anzeige der erkannten Dateipfade und einer zusätzlichen Bestätigung gezielt gelöscht werden. Der direkte Entwicklerweg kann weiterhin `Uninstall.ps1` verwenden; dafür Emby vollständig beenden und vorher eine Sicherung erstellen:

```powershell
Set-ExecutionPolicy -Scope Process Bypass -Force; .\Uninstall.ps1
```

Das Skript beendet gegebenenfalls den Gateway-Prozess, prüft die gespeicherten Migrationsinformationen, stellt die frühere Emby-Portkonfiguration wieder her, entfernt die installierten Plugin-/Gatewaydateien und bietet das Entfernen der Firewallregeln an. Wenn die aktuelle `system.xml` zwischenzeitlich manuell geändert wurde und nicht mehr dem erwarteten Zustand entspricht, kann der automatische Rückbau aus Sicherheitsgründen verweigert werden. Dann muss die Konfiguration manuell geprüft werden.

## 12. Typische technische Probleme

**Globale Suche funktioniert nicht, SMD-Kanäle schon:** Gateway-Prozess und `gateway-ports.json` prüfen; den aktuellen Client-Port für den Health-Endpunkt verwenden und den internen Backend-Port auf lokale Erreichbarkeit prüfen.

**Emby nach Update nicht erreichbar:** Portaufteilung, Windows-Firewall, Routerfreigabe und `system.xml` prüfen. Nicht ohne Sicherung ändern.

**Health erfolgreich, aber keine externen Treffer:** Gateway-Log auf erkannte globale Suche prüfen; danach Radarr/Sonarr-Aktivierung, API-Keys und Erreichbarkeit prüfen.

**Internes Backend von anderem Rechner nicht erreichbar:** Beabsichtigt. Emby-Clients sollen ausschließlich den Gateway-Client-Port verwenden.

**Installer meldet Port belegt:** Emby beenden, die in der Fehlermeldung genannte Portnummer mit `Get-NetTCPConnection -State Listen -LocalPort <Port>` prüfen und andere Prozesse nicht ungeprüft beenden.

**Gateway startet nicht:** Fehlende EXE, belegte Ports, Firewallfehler oder abweichende Emby-Portkonfiguration prüfen.

## 13. Nutzung auf eigene Gefahr – Testumfang und Haftung

Smart Media Discovery ist ein privates Hobby- und Bastelprojekt und wird ohne kommerziellen Anspruch und ohne zugesicherten Support zur Verfügung gestellt. Installation und Nutzung erfolgen auf eigene Gefahr und Verantwortung.

### Testumfang

Smart Media Discovery wurde bisher ausschließlich auf einem einzelnen Rechner mit den in dieser Anleitung beschriebenen technischen Voraussetzungen getestet. Ein systematischer Test auf anderen Hardwarekonfigurationen, Windows-Versionen, Emby-Installationen, Netzwerkumgebungen oder Emby-Clients hat nicht stattgefunden. Trotz Tests können Fehler, Inkompatibilitäten und unerwartete Funktionsstörungen nicht ausgeschlossen werden.

### Keine Funktionsgarantie

Es wird keine Garantie für eine fehlerfreie, unterbrechungsfreie oder uneingeschränkt ordnungsgemäße Funktionsweise übernommen. Insbesondere wird nicht zugesichert, dass sämtliche Funktionen auf jeder Systemkonfiguration wie vorgesehen arbeiten oder dass bei Installation, Aktualisierung und Betrieb keine Datenverluste oder sonstigen Beeinträchtigungen auftreten.

Vor der Installation und vor jedem größeren Update wird dringend empfohlen, vollständige Sicherungen der relevanten Emby-, SMD-, Radarr- und Sonarr-Daten anzulegen.

### Haftung

Die Nutzung der Software erfolgt auf eigenes Risiko. Eine Haftung für Schäden, Datenverluste, Betriebsunterbrechungen oder sonstige Beeinträchtigungen im Zusammenhang mit Installation, Konfiguration und Nutzung wird – soweit gesetzlich zulässig – ausgeschlossen. Unberührt bleiben gesetzlich zwingende Haftungsansprüche, insbesondere bei vorsätzlichem oder grob fahrlässigem Verhalten, bei Verletzung von Leben, Körper oder Gesundheit sowie in sonstigen Fällen, in denen eine Haftungsbeschränkung gesetzlich nicht zulässig ist.

Mit Installation und Nutzung von SMD akzeptiert der Anwender, dass es sich um ein privates Entwicklungsprojekt ohne garantierten Funktionsumfang oder kommerziellen Support handelt. Diese Information ist ein allgemeiner Nutzungshinweis und ersetzt keine individuelle rechtliche Prüfung.

## 14. Zusammenfassung

SMD besteht aus dem Emby-Plugin und einem eigenständigen Search Gateway. Der Gateway-Client-Port wird aus Embys bisherigem lokalem HTTP-Port übernommen; das interne Emby-Backend erhält einen separaten freien TCP-Port. Die Zuordnung wird im Emby-Programmdatenverzeichnis gespeichert und für Update sowie Deinstallation verwendet. Vor Änderungen sind vollständige Sicherungen anzulegen.




### Lidarr-Künstlerhistorie und 404-Fallback

Für Benachrichtigungen über von SMD hinzugefügte Künstler fragt SMD zuerst `GET /api/v1/history/artist?artistId=...` ab. Wenn die Lidarr-Instanz für diesen Endpunkt HTTP 404 zurückgibt, verwendet SMD für die laufende Instanz stattdessen `GET /api/v1/history` mit dem Filter `artistIds=...` und neuester Sortierung. Die Antwort wird zusätzlich auf genau die angefragte Künstler-ID begrenzt. Ein erfolgreicher Wechsel wird einmalig protokolliert. Wenn auch die paginierte Route fehlschlägt, wartet SMD für diesen Künstler fünf Minuten bis zum nächsten Versuch; damit bleibt das Emby-Log lesbar und die Lidarr-API wird nicht bei jedem 20-Sekunden-Poll erneut mit derselben Anfrage belastet.

