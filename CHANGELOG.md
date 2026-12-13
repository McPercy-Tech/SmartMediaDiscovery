## 7.0.0.12 – Releaseversion des technischen Entwicklungsstands 0.0.0.23

**Basis:** Der Funktionsstand wurde 1:1 aus dem internen Entwicklungsstand 0.0.0.23 übernommen. Zwischen dem Entwicklungsstand 0.0.0.23 und diesem 7.0.0.12-Quellstand wurden keine zusätzlichen funktionalen Änderungen vorgenommen. Die Versionsanhebung betrifft die Produkt-, Paket-, Assembly- und zugehörigen Dokumentationsangaben.



- Wikidata-Filme in „Neue Filme“, „Bekannte Filme“ und „Demnächst“ zeigen ihr Statusbanner auch dann, wenn weder ein Wikidata-Plakat (P3383) noch ein echtes Emby-Primary-Bild verfügbar ist.
- Für diesen Fall liefert SMD ausschließlich eine vollständig transparente Bildfläche. Der vorhandene ImageEnhancer zeichnet darauf das erkannte Statusbanner (E, R, E+R, NEU bzw. den jeweiligen Unsicherheitsstatus). Es wird kein sichtbares SMD-Logo, Ersatzposter oder Szenenbild als Filmcover ausgegeben.
- Sobald ein echtes Primary-Bild verfügbar ist, wird die transparente Statusfläche nicht weiterverwendet; das Statusbanner liegt dann wie bisher auf dem echten Cover.
- Bereits gespeicherte Wikidata-Filmitems ohne Quellposter fordern einen gezielten Emby-Metadata-FullRefresh an. Zusätzlich wird nur in diesem Fall ein Image-FullRefresh angefordert. MDBList- und Serien-Refreshverhalten bleiben unverändert; `ReplaceAllMetadata=false` bleibt erhalten.
- Der Providerlauf gilt bei Wikidata-Filmen ohne Quellposter erst dann als erfolgreich, wenn Emby eine Overview und ein echtes, nicht transparentes Primary-Bild gespeichert hat. Ein Statuscanvas zählt ausdrücklich nicht als Filmcover.
- Die ImageEnhancer-Protokollierung kennzeichnet die jeweilige Filmquelle und den Status-only-Modus. Die Cachekennung wird auf v22 angehoben.
- Channel-DataVersion wird auf 87 und Artwork-URL-Revision auf 611 angehoben. Die drei Kindkacheln unter „Sonstige Listen“ erhalten weiterhin kein festes Artwork; die Elternkachel behält ihr SMD-Logo.
- Produkt-, Paket-, Plugin-Assembly-, File- und InformationalVersion werden auf `7.0.0.12` gesetzt. SMD Setup bleibt separat bei `0.4.1`, das Search Gateway bei `0.9.0`.

**Abnahmestatus:** Der Quellstand ist auf 7.0.0.12 umgestellt. Windows-Regressionstest, Plugin-/Gateway-/Setup-Build, Erstellung des neuen Pakets, Installation und Emby-Laufzeittest dieser Produktversion stehen noch aus. Die vorhandenen Binärdateien im Branch sind ältere Artefakte und müssen vor einer Freigabe neu erstellt werden.

---

## 7.0.0.11 – Sprachrefresh nach automatischem Emby-Kanalrefresh

- Behebt den Fehler, bei dem nach einem Emby-Neustart mit automatischem `RefreshInternetChannels` die Serienbeschreibungen in normalen und gemischten MDBList-Listen wieder auf den englischen MDBList-Fallback zurückfielen.
- Der Sprach-Bridge wartet jetzt batchweise, bis Embys automatische Metadatenläufe für die Kanalitems beendet sind. Erst danach lädt er die gespeicherten Items erneut aus Embys Datenbank und prüft den Sprachmarker.
- Sprachmarker speichern jetzt die bevorzugte Sprache und einen SHA-256-Fingerprint der zuletzt erfolgreich gelieferten Overview. Ein vorhandener Marker unterdrückt den Refresh nur noch, solange die tatsächlich gespeicherte Beschreibung byte-/inhaltlich mit diesem Fingerprint übereinstimmt.
- Wird eine zuvor lokalisierte Beschreibung beim nächsten automatischen Kanalrefresh durch den MDBList-Fallback ersetzt, erkennt SMD die Abweichung und startet den gezielten Emby-Sprachrefresh erneut.
- Der Sprachmarkerordner wird auf `smd-mdblist-language-refresh-v4` angehoben. Bestehende v3-Marker werden einmalig nicht weiterverwendet; gespeicherte MDBList-Einträge werden neu geprüft.
- Normale MDBList-Serienlisten und Serien in gemischten Listen verwenden weiterhin denselben Sprach-Bridge-Pfad. Die Film-/Serien-Bestandslogik, Poster und nicht-MDBList-Quellen werden nicht geändert.
- Die Refresh-Queue wird für die Einträge eines Batches gemeinsam überwacht, statt für jedes Item nacheinander drei Leerlaufprüfungen auszuführen.
- Channel-DataVersion 81, Artwork-URL-Revision 610, ImageEnhancer v21, MDBList-Metadatenmarker v2, Gateway 0.9.0 und Setup 0.4.1 bleiben unverändert.
- `Test-SMD711.ps1` ergänzt Regressionstests für die Fingerprint-Marker, die Reihenfolge nach dem Emby-Channelrefresh und die durchgängige Versionierung.

Abnahmegrenze: Quellcode und statische Regressionstests sind vorbereitet. Windows-Builds, Paket-Erstellung, Setup-Build, Installation und Emby-Neustart-/Channel-Refresh-Laufzeittests müssen noch auf dem Zielrechner erfolgen.

## 7.0.0.10 – MDBList-Serienrobustheit und E-Badge-Farben

- Reine Emby-Treffer (E) erhalten jetzt die Farbe passend zum Medientyp: Filme werden in Radarr-Orange, Serien in Sonarr-Hellblau dargestellt. Die Ermittlung des Emby-/Radarr-/Sonarr-Bestands bleibt unverändert.
- Die ImageEnhancer-Cachekennung wird auf SMD-cover-banner-v21-smd710-media-type-e-badge angehoben, damit bereits gerenderte blaue Film-E-Kacheln nicht aus dem alten Bildcache weiterverwendet werden.
- Im MDBList-Serien-Datenmodell sind id, release_year und year nullable. Die API kann einzelne Zahlenfelder auslassen oder mit JSON-null liefern; solche Einträge brechen dadurch nicht mehr die Deserialisierung der gesamten Seite ab.
- Die Folgepfade verwenden null-sichere Jahreswerte. Poster werden zuerst über die MDBList-ID und ersatzweise über die TMDb-ID gesucht. Fehlt auch eine verwertbare MDBList-ID, bleibt der Eintrag über vorhandene externe IDs oder die bereits vorhandene Titel-/Jahr-Fallbackkennung identifizierbar.
- Channel-DataVersion 81, Artwork-URL-Revision 610, Metadatenmarker, MDBList-Sprachmarker, Gateway 0.9.0 und SMD Setup 0.4.1 bleiben unverändert.
- Test-SMD710.ps1 ergänzt statische Regressionstests für die E-Farbzuordnung, die nullable MDBList-Felder, die Poster-/ID-Fallbacks und die durchgängige Versionierung.

Abnahmegrenze: Quellcode und statische Regressionstests sind vorbereitet. Beide Windows-Builds, Erstellung des neuen SMD-Pakets, Setup-Build, Installation und Emby-Laufzeittests müssen noch auf dem Zielrechner erfolgen. Die eingecheckte SMD-Package.zip und die bisherige Setup-Anzeige beziehen sich noch auf 7.0.0.5. Die Setup-interne Version bleibt 0.4.1.

# Changelog – Smart Media Discovery

## 7.0.0.9 – Deutsche MDBList-Metadaten für Filme und Serien

- `DateLastRefreshed` wird mit `default(DateTimeOffset)` statt über eine implizite `DateTime`-Konvertierung zurückgesetzt. Dadurch entfällt der Laufzeitabsturz am minimalen Datum unter positiven lokalen UTC-Offsets, der den gezielten Sprachrefresh bisher vor dem Metadatenabruf abbrach.

- Wiederherstellung der bewährten MDBList-Beschreibungen: Film-, Serien- und gemischte Listen fordern erneut `poster,description` an. Das Feld `description` wird bevorzugt, `overview` bleibt Rückfallwert.
- Die MDBList-Overview bleibt auf der Emby-Kachel als sofort sichtbarer Fallback erhalten. Sie wird nicht mehr vorsorglich entfernt, bevor ein deutscher Emby-Metadatenanbieter tatsächlich eine neue Beschreibung geliefert hat.
- Der SmdChannelMetadataLanguageBridge setzt `BaseItem.PreferredMetadataLanguage` auf Embys `PreferredMetadataLanguage`, ersatzweise `UICulture`, und ruft `IProviderManager.RefreshFullItem` direkt auf derselben gespeicherten Item-Instanz auf.
- Nach erfolgreichem Emby-Metadatenrefresh ersetzt eine gelieferte Emby-Overview den MDBList-Fallback. Liefert Emby keine Overview oder schlägt der Refresh fehl, wird der vorherige MDBList-Fallback wiederhergestellt. Ein Sprachmarker wird nur bei erfolgreicher Emby-Overview geschrieben.
- Der Sprachrefresh wird zusätzlich an Embys Scheduled Task `RefreshInternetChannels` gekoppelt. Nach erfolgreichem Abschluss lädt SMD die zu bereits gespeicherten MDBList-Film- und Serieneinträgen gehörenden Seiten erneut von MDBList und plant den Sprachrefresh ein. Ein Öffnen jeder einzelnen Kachel ist dafür nicht erforderlich.
- Auch ältere gespeicherte Einträge aus dem bisherigen 7.0.0.5-Paket werden erkannt: Film-IDs mit dem früheren `mdblist...`-Format sowie Serien mit `SmdSeriesDiscovery` und `smd-series-v2-` bleiben kompatibel; Sonarr-Suchergebnisse sind ausgenommen.
- Der gezielte Refresh verwendet `MetadataRefreshMode.FullRefresh`, `ImageRefreshMode.ValidationOnly` und `ReplaceAllMetadata=false`. Damit laufen Metadatenanbieter erneut, ohne entfernte Bildanbieter aufzurufen oder alle vorhandenen Metadaten zu ersetzen.
- Die Emby-Refresh-Queue wird mit `BaseItem.InternalId` (numerische ID) überwacht. Änderungen an Item-Overviews werden mit `ILibraryManager.UpdateItem` gespeichert. Der Sprachmarker lautet `smd-mdblist-language-refresh-v3` und wird pro Item/Sprache erst nach erfolgreicher lokalisierter Overview geschrieben.
- Normale MDBList-Film- und Serienlisten sowie gemischte Listen behalten ihre bisherigen SMD-Bestands-, Poster- und Item-Verarbeitungswege. Nicht-MDBList-Quellen bleiben unverändert.
- Channel-DataVersion 81, Artwork-URL-Revision 610, ImageEnhancer-Cachekennung v20, Gateway 0.9.0 und SMD Setup 0.4.1 bleiben unverändert.
- `Test-SMD709.ps1` ergänzt statische Regressionstests für die MDBList-Sprachkorrektur und die zugehörigen Bestands- und Refresh-Pfade.
- Separater offener Punkt: Der zuvor angesprochene fehlerhafte MDBList-Serienlistenfall ist ausdrücklich noch nicht behoben und bleibt als eigener Punkt vorgemerkt.
- Abnahmegrenze: GitHub-Quellcode und Regressionstest sind vorbereitet. Windows-.NET-Build, Paket-Erstellung, Installation sowie Emby-Laufzeittest müssen noch auf dem Zielrechner erfolgen. Vorhandene Release-Binärdateien bleiben bis dahin auf 7.0.0.5.
## 7.0.0.8 – Sprachrichtige MDBList-Film-Inhaltsangaben über Emby (unzureichender Zwischenstand)

- MDBList-Filmlisten forderten nur noch Poster an und übernahmen keine sprachuneindeutigen Film-Beschreibungen.
- Die Version überließ die Film-Overview jedoch ohne explizite Sprachweitergabe Emby. Dadurch blieben Film-Inhaltsangaben leer; die Serienbeschreibungen wurden weiterhin aus MDBList übernommen und waren bei den Stichproben englisch.
- Dieser Ansatz war nicht ausreichend und wird in 7.0.0.9 durch die explizite Emby-Sprachweitergabe sowie die Korrektur der Serienpfade ersetzt.
- Das damalige Paket blieb auf 7.0.0.5; ein Windows-Build und Emby-Laufzeittest wurden nicht durchgeführt.

## 7.0.0.7 – MDBList-Film-Item-IDs und erste Beschreibungsübernahme

- Normale und gemischte MDBList-Filmlisten übergeben die stabile FolderKey-Listenkennung an denselben bestehenden Film-Erzeugungspfad wie die Serienlisten.
- Film-Item-IDs enthalten die Listenkennung statt nur den Anzeigenamen. Gleichnamige Listen verschiedener MDBList-Benutzer erzeugen dadurch getrennte Emby-Kanaleinträge.
- MDBList-Filme erhielten zunächst einen separaten einmaligen Metadaten-Refresh-Marker `metadata-refresh-mdblist-v1`, je Listenkennung und Film-ID; andere Filmquellen behielten `v48`.
- Die erste 7.0.0.7-Implementierung übernahm MDBList-Beschreibungen als vorläufiges Overview. Da diese Beschreibungen nicht zuverlässig die Spracheinstellung von Emby berücksichtigen, wird dieses Verhalten mit 7.0.0.8 korrigiert.
- Die Overview-Beschreibung wurde nicht gesperrt. Emby sollte sie weiterhin durch eigene Metadatenanbieter aktualisieren können; die Sprachkorrektur in 7.0.0.8 überlässt die Film-Overview nun vollständig Emby.
- Der per-Film-Logeintrag `SMD-MDBLIST-MOVIE-ITEM` wurde für Listenkennung, eindeutige Item-ID und Metadaten-Refresh ergänzt.
- Channel-DataVersion 81, Artwork-URL-Revision 610, ImageEnhancer-Cachekennung v20 und Gateway 0.9.0 blieben unverändert.

## 7.0.0.6 – MDBList-Filmbeschreibungen beim ersten Laden

- Normale MDBList-Filmlisten fordern jetzt `poster,description` an. Das Feld `description` wird in das Film-Datenmodell übernommen; `overview` dient als Rückfall.
- Gemischte MDBList-Listen übernehmen die bereits angeforderten und deserialisierten Beschreibungen jetzt auch für Filme. Die Serienverarbeitung bleibt unverändert.
- Die MDBList-Seitencaches erhalten neue Kennungen (`movie/poster-description-v3` und `unified-array/poster-description-v4`), damit keine zuvor ohne Filmbeschreibung gespeicherten Ergebnisse wiederverwendet werden.
- Emby-Logs weisen die Anzahl übernommener Filmbeschreibungen für normale und gemischte MDBList-Listen aus.
- Der direkte Installer verwendet für Plugin-/Skia-Dateien wieder das bewährte `Copy-Item -Force` mit vorhandenen Sicherungen und Rollback. Die zuvor ergänzte `File.Replace(..., $null, ...)`-Routine scheitert unter Windows PowerShell 5.1 und wurde entfernt.
- Channel-DataVersion `81`, Artwork-URL-Revision `610`, Metadatenmarker `v48`, ImageEnhancer-Cachekennung `v20`, Gateway `0.9.0`, Emby-Item-IDs, Artworks und Benutzeroberfläche bleiben unverändert.
- Produkt-/Paket-/Plugin-Assemblyversion auf `7.0.0.6` angehoben; SMD Setup bleibt bei `0.4.1`.
- `Test-SMD706.ps1` ergänzt statische Regressionstests für den Beschreibungsabruf und die Versionierung.
- **Abnahmegrenze:** GitHub-Quellcode und statische Prüfungen sind vorbereitet. Windows-.NET-Build, Paket-Erstellung, Installation und Emby-Laufzeittest müssen noch auf dem Zielrechner erfolgen. Die vorhandenen Release-Binärdateien bleiben bis dahin auf 7.0.0.5.

## 7.0.0.5 – Update- und Rollback-Stabilisierung / SMD Setup 0.4.1

- Korrigiert den Updatefehler bei einer bereits von einem anderen Prozess geöffneten `libSkiaSharp.dll`.
- Vorhandene `SkiaSharp.dll` und `libSkiaSharp.dll` werden anhand SHA-256 verglichen. Identische 2.88.9-Dateien werden nicht erneut kopiert oder überschrieben.
- Abweichende gemeinsame Laufzeitdateien werden vor jeder Sicherung oder sonstigen Installationsänderung auf exklusive Ersetzbarkeit geprüft. Bei einer Dateisperre bricht das Setup mit einer verständlichen Meldung ab, bevor Plugin-, Gateway- oder Portdateien verändert werden.
- Plugin- und Skia-Dateien werden über temporäre Dateien im Zielverzeichnis atomar ausgetauscht.
- Rollback-Mutationsflags werden erst nach erfolgreichem Austausch gesetzt. Eine wegen einer Dateisperre gar nicht geänderte DLL wird deshalb nicht unnötig zurückgeschrieben.
- Die Wiederherstellung vorhandener Dateien erfolgt ebenfalls atomar.
- Die direkte Build-Installation `Build-And-Install.ps1` verwendet dieselbe Hash-, Sperr- und Rollback-Absicherung und führt die Prüfung vor Firewalländerungen aus.
- SMD Produkt-/Paket-/Plugin-Assemblyversion: `7.0.0.5`; Setup-Version separat auf `0.4.1` angehoben.
- Die fertige `SMD-Setup.exe` wird von `Build-Setup.ps1` direkt im Projekt-Hauptverzeichnis abgelegt; `SMD-Package.zip` bleibt unter `Release`. Das Setup sucht die ZIP neben sich oder automatisch unter `Release`.
- Cache- und Artwork-Kennungen bleiben unverändert: Channel-DataVersion 81, Artwork-Revision 610, Metadatenmarker v48, ImageEnhancer-Cachekennung v20.
- Die statischen Prüfungen prüfen die neue DLL-Update- und Rollbacklogik. Ein echter Windows-Build und ein erneuter Update-/Reparatur-Laufzeittest bleiben erforderlich.

## 7.0.0.4 – Konsolidierter Gesamtstand

- Zusammenführung der vorherigen 7.0.0.3-Quellen und Setup-0.4.0-Korrekturen.
- Produkt-, Paket- und Plugin-Assemblyversion auf `7.0.0.4` angehoben; Setup blieb bei `0.4.0`.
- Nachfolgender Windows-Build und Update-Test machten einen C#-Schnittstellenfehler sowie die hier in 7.0.0.5 behobene Dateisperre der nativen Skia-Laufzeit sichtbar.

## SMD Setup 0.4.0 – gebündelter Abschlussstand (Zwischenstand vor 7.0.0.4)

- Eigenständige Windows-x64-Setup-Anwendung mit gemeinsamer Engine für Installieren, Aktualisieren, Reparieren und Deinstallieren.
- Verständlicher Firewall-Dialog vor einer möglichen UAC-Abfrage: Gateway-Client-Port eingehend erlauben; internen Backend-Port ausdrücklich nur lokal auf demselben PC verwenden und direkte eingehende Netzwerkzugriffe blockieren. Keine Router-/FRITZ!Box-Portweiterleitung für den Backend-Port.
- Wahl zwischen automatischer Firewallverwaltung mit Windows-Sicherheitsabfrage und Fortsetzung ohne automatische Firewalländerung; die Installation wird bei manueller Wahl nicht wegen fehlender UAC-Rechte abgebrochen.
- Deinstallationsdialog mit Standardoption „Einstellungen behalten“ sowie optionaler, zusätzlich bestätigter Löschung ausschließlich eindeutig erkannter SMD-Konfigurationsdateien. Der konkrete Speicherort wird angezeigt; der übrige Emby-Konfigurationsordner bleibt unangetastet.
- Info-Seite und Installationsanleitung erklären Ports, Gateway, Firewall, UAC, Sicherungen, Rollback und Konfigurationsbehandlung.
- SMD-eigene Source-Available-Non-Commercial-Lizenz sowie Drittanbieter- und .NET-Runtime-Hinweise werden im Release-Verzeichnis und im SMD-Paket mitgeführt. Die Lizenz weist ausdrücklich darauf hin, dass die Beschränkung kommerzieller Nutzung nicht mit einer OSI-anerkannten Open-Source-Lizenz gleichzusetzen ist.
- Paketvalidator verlangt neben den Nutzdateien auch Lizenz-, Drittanbieter- und Installationshinweise.
- Die SMD-Plugin-/Gateway-Funktionen, Artwork-Revisionen, Cacheversionen und Ports bleiben gegenüber dem 7.0.0.3-Produktstand unverändert.
- Damaliger Zwischenstatus: Die neuen 0.4.0-Dialoge und das Lizenzpaket benötigten noch den abschließenden Windows-Build und die Sichtprüfung. Diese Abnahme ist im Eintrag 7.0.0.4 dokumentiert.

## 7.0.0.3 – Gemeinsame Setup-Installationsengine (Entwicklungsstand)

- Reines Wartungs-/Setuprelease auf Basis von 7.0.0.2. SMD-Funktionen, Navigation, Benutzeroberfläche, Artworks, Integrationen und Gateway-Suchlogik bleiben unverändert.
- Produkt-/Paketversion sowie Plugin-Assembly-, File- und InformationalVersion werden auf `7.0.0.3` angehoben.
- Der bisherige Entwicklungsweg `Build-And-Install.ps1` bleibt erhalten: Er baut Plugin und Gateway und installiert direkt in die lokale Emby-Installation.
- Das separate Projekt `setup/SMD.Setup/` erzeugt eine eigenständige Windows-x64-Windows-Forms-Anwendung (Setup-interne Version `0.3.0`). Das Setup benötigt beim Anwender weder .NET SDK noch zusätzliche .NET Runtime oder PowerShell.
- Das austauschbare `SMD-Package.zip` enthält Plugin, Skia-Abhängigkeiten und Gateway mit Manifest sowie SHA-256-Prüfsummen. Das Setup validiert dieses Paket vor jeder Bereitstellung.
- `Build-ReleasePackage.ps1` baut Plugin/Gateway und erstellt ausschließlich `SMD-Package.zip`; `Build-Setup.ps1` baut ausschließlich `SMD-Setup.exe`. Beide Build-Wege benötigen auf dem Entwicklungsrechner .NET SDK 10 oder neuer.
- Eine gemeinsame Setup-Engine enthält vier Aktionen: Installieren, Aktualisieren, Reparieren und Deinstallieren. Installieren/Aktualisieren/Reparieren verwenden denselben Staging-, Sicherungs-, Portmigrations-, Bereitstellungs-, Prüf- und Rollback-Ablauf.
- Die Engine erkennt Emby im aktuellen Windows-Benutzerprofil, verlangt einen beendeten Emby-Prozess, übernimmt bei Neuinstallation den bisherigen lokalen HTTP-Port als Gateway-Client-Port und erhält bei Wartungsaktionen das gespeicherte Client-/Backend-Portpaar.
- `PublicPort` wird nicht geändert. Die Emby-HTTP-/Proxy-/UPnP-Konfiguration wird anhand der gespeicherten vorherigen Werte zurückgesetzt.
- Plugin-/Gatewaydateien werden vor und nach der Installation anhand der Paketmanifest-Prüfsummen geprüft. Unsichere Paketpfade, unbekannte zusätzliche Plugin-/Native-Dateien und parallele Setup-Aktionen werden abgewiesen.
- Die Windows-Firewall wird aus dem Setup über die Windows-Firewall-COM-Schnittstelle verwaltet. Nur die Firewalländerung löst bei Bedarf eine separate UAC-Bestätigung aus; das Setup ruft dafür keine PowerShell auf.
- Bei der Deinstallation werden Plugin-DLL, private native Laufzeit, Gateway und Portdateien als Sicherheitskopien verschoben. Plugin-Konfiguration, API-Schlüssel und die gemeinsam genutzte `SkiaSharp.dll` bleiben erhalten.
- Fix 1: Gateway-Publish-Dateien werden einzeln mit erhaltener Verzeichnisstruktur in das Release-Paket übernommen. Das Setup-Fenster ist vergrößerbar und der Aktionsbereich scrollbar.
- Fix 2: ZIP-Pfade werden unter Windows PowerShell 5.1 vor dem Manifestvergleich normalisiert; Backslashes und Manifest-Slashes werden korrekt einander zugeordnet. Doppelte Einträge nach Normalisierung werden abgewiesen.
- `Test-SMDSetup.ps1` ergänzt die read-only Quellcodeprüfungen für die gemeinsame Installationsengine.
- **Abnahmegrenze:** Die 7.0.0.3-Setup-Engine ist als Quellcode implementiert, aber noch nicht mit .NET SDK 10 unter Windows kompiliert und noch nicht gegen eine Emby-Installation zur Laufzeit getestet. Installieren, Aktualisieren, Reparieren, Fehler-Rollback und Deinstallieren müssen separat auf dem Windows-Zielrechner geprüft werden. Bis zur Freigabe bleibt SMD 7.0.0.2 der produktive Fallback.

## 7.0.0.2 – Variable Gateway-Ports und Installer-Portmigration

- Der Gateway-Client-Port wird beim ersten Setup aus Embys bisherigem `HttpServerPortNumber` übernommen; der Installer wählt für das interne Emby-Backend automatisch einen freien TCP-Port (bevorzugt ab `8097`).
- Bei einer vorhandenen SMD-Portmigration übernimmt der Installer den gespeicherten Client-/Backend-Port aus `PortMigration.json`. Der bestehende 7.0.0.1-Stand mit `8096/8097` wird ohne Portwechsel migriert.
- `PublicPort` bleibt unverändert. Damit bleiben auch abweichende öffentliche Ports möglich; die Routerweiterleitung muss auf den lokalen Gateway-Client-Port zeigen.
- Der Installer prüft beide Ports durch Listener-Abfrage und tatsächlichen TCP-Bindetest; Embys konfigurierter lokaler HTTPS-Port wird bei der Backend-Auswahl ausgespart. Er richtet dynamische Firewallregeln ein und sichert die Portzuordnung in `SmartMediaDiscovery\gateway-ports.json`.
- Plugin-Gateway-Prozess, SystemInfo-Proxy und SMD-Artwork-URLs verwenden dieselbe vom Installer gespeicherte Portzuordnung. Die Artwork-URL-Revision `610`, Channel-DataVersion `81`, Suchlogik, UI und Artworks bleiben unverändert.
- Die Deinstallation liest die dynamische Portzuordnung, entfernt die passenden Firewallregeln und stellt den ursprünglichen Emby-Port sowie die vorherigen Proxy-/UPnP-Werte wieder her.
- Radarr, Sonarr und Lidarr bleiben unverändert; ihre URLs und Ports werden weiterhin ausschließlich in den jeweiligen SMD-Einstellungen konfiguriert.
- Produkt-/Paketversion sowie Plugin-Assembly-, File- und InformationalVersion: `7.0.0.2`.
- **Abnahmegrenze:** Dieses ZIP enthält den vollständigen Quellstand und Build-/Installationsskripte. Ein echter Windows-x64-.NET-Build, PowerShell-5.1-Test und Emby-Laufzeittest müssen auf dem Zielrechner erfolgen.

## Historische Changelog-Einträge

## 7.0.0.1 – MDBList-Serienbeschreibungen

- Fehlerkorrektur: MDBList-Serienlisten fordern jetzt `poster,description` über `append_to_response` an. Das API-Feld `description` wird in die Emby-Inhaltsangabe übernommen; `overview` bleibt als Rückfall für ältere/abweichende Antworten bestehen.
- Gemischte MDBList-Listen fordern ebenfalls `description` an und übernehmen es für Serien-Einträge. Die bisherige Filmbehandlung in gemischten Listen bleibt unverändert.
- Die Emby-Diagnose zählt gelesene Serienbeschreibungen für Serien- und gemischte Listen, damit die API-Rückgabe im Log überprüfbar ist.
- MDBList-interne Seiten-Cachekennungen wurden angepasst, damit Poster-/Beschreibungsergebnisse nicht unter dem alten Cacheformat weiterverwendet werden.
- Produkt-/Paketversion sowie Plugin-Assembly-, File- und InformationalVersion: `7.0.0.1`.
- Channel-DataVersion `81`, Artwork-URL-Revision `610`, Emby-Item-IDs, Artworks, Gateway-Konfiguration und Benutzeroberfläche bleiben unverändert.
- Build, Installation und Emby-Laufzeittest müssen wie üblich auf dem Windows-x64-Zielsystem durchgeführt werden; dieses Quellpaket enthält keine vorgebaute DLL.

## 7.0.0.0 – Reines Versionsrelease

- Der unveränderte Quell- und Funktionsstand aus 6.0.10 wird unter der Zielversion 7.0.0.0 geführt.
- Produkt-/Paketversion sowie Plugin-Assembly-, File- und InformationalVersion lauten `7.0.0.0`; die User-Agent-Versionsangaben lauten `7`.
- Keine Funktions-, UI- oder Artwork-Änderung gegenüber 6.0.10. Channel-DataVersion `81`, Artwork-URL-Revision `610`, Emby-Item-IDs und Gateway-Konfiguration bleiben unverändert.

## 6.0.10 – Einheitlicher SMART-MEDIA-DISCOVERY-Kopf-Banner

- Der obere Schriftbanner von **Benachrichtigungen** und **Über SMD** entspricht exakt der Filme-Kachel: gleiche Abmessungen, Position, Rundung, Schrift und derselbe Abstand zum Kartenrand.
- Nur die zwei zugehörigen PNGs wurden gegenüber 6.0.9 geändert; die Motive und unteren Banner blieben erhalten. Die anderen 18 PNG-Ressourcen waren byte-identisch mit 6.0.9.
- Neue Emby-Item-IDs `notifications-root-v4` und `about-v4`; die vorherigen IDs bleiben als Routing-Aliase erhalten. Channel-DataVersion `81`, Artwork-URL-Revision `610`.
- Keine Funktionsänderung an Radarr, Sonarr, Lidarr, Benachrichtigungen oder Gateway. Der freigegebene Lidarr-Hinweis aus 6.0.9 blieb bestehen.
- Produkt-/Paketversion `6.0.10`, Plugin-Assembly `6.0.10.0`.


## 6.0.9 – finale Artwork-Korrekturen und präzisierter Lidarr-Hinweis

- Basiert ausschließlich auf dem 6.0.8-Quellstand; keine neuen Funktionen und keine Änderung an Such-, Übergabe-, Bestands-, Benachrichtigungs- oder Gateway-Logik.
- **Benachrichtigungen:** freigegebenes Benachrichtigungsmotiv mit dunklem Außenrand, nach innen versetztem cyanfarbenem Rahmen und kurzem cyanfarbenem Abschlussstrich unter dem Banner.
- **Über SMD:** zentrales Motiv etwas verkleinert und nach oben verschoben; der Abstand zum unteren Banner ist sichtbar größer. Kopfzeile, Rahmen, Farben, Symbole und Banner bleiben erhalten.
- Die geänderten Kacheln erhalten neue Emby-Item-IDs `notifications-root-v3` und `about-v3`; die Vorgänger-IDs `notifications-root-v2` und `about-v2` bleiben als Routing-Aliase akzeptiert. Die Musik-Hilfe erhält die neue Item-ID `smd-help-music-6-0-9-photo-v4`.
- Der technische Lidarr-Hinweis wird gekürzt und eindeutig formuliert: Künstler-Suchergebnisse aus Lidarr werden in Emby mit dem Medientyp „Video“ angezeigt; es bleiben Künstler-Treffer, eine separate Anzeige als Künstler ist über die verwendete Emby-Kanalschnittstelle nicht möglich.
- Channel-DataVersion `80`, Artwork-URL-Revision `609`; die übrigen 18 PNG-Ressourcen, alle Funktionskonstanten, Gateway-Ports `8096`/`8097`, 15-Sekunden-Schutzgrenze und 500-ms-Debounce bleiben unverändert.
- Produkt-/Paketversion `6.0.9`, Plugin-Assembly `6.0.9.0`.
- **Abnahmegrenze:** Dieses Paket enthält Quellcode, Bilder und Prüfskripte. .NET-Build, Windows-Installation und Emby-/Client-Laufzeittests müssen auf dem Windows-Zielrechner erfolgen.

## 6.0.8 – Lidarr-Hinweis in der Musik-Hilfe

- Ergänzt die Musik-Hilfe um einen sachlichen Hinweis zur Emby-Darstellung von Lidarr-Künstlern: Die Emby-Kanalschnittstelle bietet für diese Treffer keinen nativen Personen-/Künstlertyp. SMD liefert sie deshalb als Foto-Medieneinträge; Emby kann sie in der Typanzeige weiterhin als „Video“ führen.
- Keine Änderung an Lidarr-Suche, Bestandskennzeichen, Herz-Übergabe, Benachrichtigungslogik, Artwork-Dateien oder Sucharchitektur.
- Die Musik-Hilfe erhält eine neue Channel-Item-ID; Channel-DataVersion wird auf `79` erhöht, damit Emby den aktualisierten Hilfetext neu abruft. Artwork-URL-Revision bleibt `608`.
- Produkt-/Paketversion `6.0.8`, Plugin-Assembly `6.0.8.0`. Gateway-Ports `8096`/`8097`, 15-Sekunden-Schutzgrenze, 500-ms-Debounce und bestehende Integrationen bleiben unverändert.
- **Abnahmegrenze:** Lokale statische Quellpaketprüfungen sind enthalten. .NET-Build, Windows-Installation und Emby-Client-Laufzeittests müssen auf dem Windows-Zielrechner erfolgen.

## 6.0.7 – Lidarr-History-Fallback und Artwork-Feinschliff

- Dieses aktualisierte 6.0.7-Quellpaket enthält zusätzlich den nach dem Emby-Logabgleich ermittelten Artwork-Cache-Fix. Produktversion `6.0.7` und Assemblyversion `6.0.7.0` bleiben bewusst unverändert.

- Behebt den im Emby-Log vom 02.12.2026 sichtbaren wiederkehrenden HTTP-404-Fehler beim Abruf der Lidarr-Künstlerhistorie: SMD verwendet weiterhin zuerst `/api/v1/history/artist`; bei HTTP 404 wird auf `/api/v1/history` mit `artistIds`-Filter und neuester Sortierung zurückgefallen.
- Der Fallback wird pro Lidarr-Instanz im laufenden Plugin-Prozess gemerkt. Die Resultate werden zusätzlich strikt auf die angefragte `LidarrArtistId` gefiltert.
- Erfolgreicher Wechsel auf den Fallback wird einmal pro Künstler protokolliert. Scheitert auch die Ersatzroute, wird der nächste Versuch für diesen Künstler fünf Minuten ausgesetzt und der Fehler höchstens nach Ablauf dieses Intervalls erneut protokolliert.
- Der obere Schriftzug `SMART MEDIA DISCOVERY` auf der Hauptkachel **Benachrichtigungen**, **Über Smart Media Discovery** und allen neun Hilfe-Artworks erhält dieselbe gut lesbare Größe wie auf den Hauptkacheln. Motive, Nummernkreise und Kachelstruktur bleiben erhalten; die Zusatzzeilen `/ HILFE` und `/ ÜBERSICHT` entfallen zugunsten des einheitlichen Marken-Schriftzugs. Die geänderten Bilder erhalten neue Emby-Item-IDs, unveränderte Serien-/Musik-Hauptkacheln behalten ihre IDs.
- Die Popcorn-Verpackungen auf **Filme**, **Filme + Serien** und **MDB-Listen** wechseln von Rot/Weiß zu Dunkelblau/Cyan; die Popcorn-Färbung wird auf Weiß/ice-blue abgekühlt. Andere Motive und Navigationstitel bleiben unverändert.
- Nach dem Emby-Laufzeittest wurde sichtbar, dass DataVersion/URL-Revision allein die gespeicherten Primary-Bilder der bestehenden Channel-Items nicht zuverlässig erneuerten.
- Deshalb nur die tatsächlich geänderten festen Artwork-Kacheln mit neuen versionierten Channel-Item-IDs ausgegeben (Filme, Filme + Serien, Benachrichtigungen, MDB-Listen-Einstiege und About-Root); alte Folder-IDs bleiben als Routen-Aliase akzeptiert. Serien-/Musik-Hauptkacheln behalten ihre stabilen IDs.
- Alle neun Hilfe-Kacheln erhalten neue `photo-v3`-IDs (Musik/Filme+Serien `photo-v2`), damit Emby frische Media-Entities und Primary-Bilder erstellt.
- Channel-DataVersion auf `78` und Artwork-URL-Revision auf `608` erhöht. ImageEnhancer-Cache `v20`, Metadatenmarker `v48`, Bannerfarben und Bannergeometrie bleiben unverändert.
- Produkt-/Paketversion `6.0.7`, Plugin-Assembly `6.0.7.0`. Gateway-Ports `8096`/`8097`, 15-Sekunden-Schutzgrenze, 500-ms-Debounce und alle bisherigen Radarr-/Sonarr-/Lidarr-Funktionen bleiben erhalten.
- **Abnahmegrenze:** Statische Quelltext- und Paketprüfungen können lokal ausgeführt werden. Der .NET-Build, die Installation und der tatsächliche Lidarr-/Emby-Runtime-Test müssen auf dem Windows-Zielrechner erfolgen.

## 6.0.6 – Navigations-Artwork, dynamische Listen-Cover und Cachebereinigung

- Paket-/Pluginversion auf `6.0.6` / `6.0.6.0` angehoben; dies ist ein Wartungsrelease auf Basis des letzten 6.0.5-TestFix1-Quellstands.
- Alte und doppelte Navigationszuordnungen bereinigt. Die Hauptkacheln **Benachrichtigungen**, **Filme**, **Filme + Serien**, **Serien**, **Musik** und **Über Smart Media Discovery** bleiben die sechs vorgesehenen Einstiege; Emby bestimmt die Anzeigereihenfolge.
- Die Hauptkacheln Filme, Filme + Serien, Serien, Musik und Benachrichtigungen erhalten ihre freigegebenen festen Artworks. **Über Smart Media Discovery**, seine neun Hilfe-Unterkacheln, IDs und Bilder bleiben unverändert.
- Universelles Such-Artwork für **Radarr-Suche**, **Sonarr-Suche** und **Lidarr-Suche**; alle drei verwenden exakt dasselbe neutrale Motiv.
- Die Einstiegskacheln für MDB-Listen in Filme und Serien heißen einheitlich **MDB-Listen** und verwenden dasselbe feste Artwork. Das technische Einstellungsfeld `MDBList-Filmlisten` bleibt aus Kompatibilitätsgründen unverändert.
- **Sonstige Listen** erhält das eigene feste Navigations-Artwork.
- Feste Cover und alte `SmdArtwork`-Zuordnungen von einzelnen MDBList-Film-, Serien- und gemischten Listenordnern entfernt. Emby soll dort das erste verfügbare Cover des ersten Listeneintrags verwenden. Die Listeninhalte behalten ihre Quellposter und SMD-Statusbanner.
- Veraltete `mdblist-root`-/`mdblist-list`-Ressourcen und ihre aktiven Bildprovider-Zuordnungen aus der eingebetteten Ressourcenliste entfernt. Die alten Marker bleiben ausschließlich für die eng begrenzte einmalige Emby-Cachemigration erhalten.
- Eine einmalige Migration entfernt bereits gespeicherte virtuelle Listenordner mit den alten `SmdArtwork`-Markierungen `mdblist-root` und `mdblist-list`, damit vorher heruntergeladene starre Primary-Bilder nicht in Emby verbleiben.
- Direkter whitelisted SMD-Artwork-Endpunkt bleibt erhalten. Acht Navigations-Artworks, neun Hilfe-Artworks, About-SMD und zwei Fallbackgrafiken (20 PNG-Ressourcen) sind eingebettet.
- Cachebereinigung: Channel-DataVersion `76`, Artwork-URL-Revision `606`, Metadatenmarker `v48` und ImageEnhancer-Cachekennung `v20`. Damit werden alte Kanal-, Bild- und Bannerzuordnungen zur Erneuerung angestoßen.
- Artwork-/Fallback-Pipeline einschließlich Statusbanner bleibt aktiv. Vorhandene Quellposter behalten Vorrang; die neutralen Fallbacks versorgen bildlose Film-, Serien-, Künstler- und Benachrichtigungseinträge.
- Regressionstestplan umfasst Radarr, Sonarr, Lidarr, Benachrichtigungsverlauf, globale Suche und dynamische Film-/Serien-/Mischlisten-Cover.
- Radarr orange, Sonarr hellblau, Lidarr grün; Bannertexte, Typografie, Schriftgröße, Geometrie und Position bleiben unverändert. Sucharchitektur mit 15-Sekunden-Schutzgrenze, 500-ms-Debounce und Herz-Handoff bleibt unverändert.
- **Abnahmegrenze:** Ein erfolgreicher Windows-.NET-Build und der Emby-/Client-Laufzeittest müssen auf dem Zielserver bestätigt werden; dieses Quellpaket enthält keine vorgebaute DLL oder Gateway-EXE.

## 6.0.5 – direkte Artwork-Versorgung für bildlose Kanal-Kacheln

- Ursache aus dem echten Emby-Log behoben: `IDynamicImageProvider` wurde bei den bildlosen Kanal-Suchergebnissen nicht aufgerufen. `ChannelItemInfo.ImageUrl` wird deshalb nun direkt mit einem lokalen SMD-Artwork-Endpunkt versorgt, wenn keine Quell-ImageUrl existiert.
- Neuer abgesicherter API-Endpunkt `/emby/SMD/Artwork/{Asset}` liefert ausschließlich eine feste Whitelist eingebetteter PNG-Dateien als `image/png`; keine beliebigen Pfade oder Ressourcen-Namen.
- Radarr-/Sonarr-Kacheln erhalten bei fehlendem Quellposter den Hochkant-Fallback, Lidarr-Künstler den quadratischen Photo-Fallback. Benachrichtigungen wählen das passende Format anhand der Quelle. Vorhandene Quellposter behalten Vorrang.
- About-SMD-Root, neun Hilfe-Kacheln sowie MDBList-Root-/Listen-Kacheln verwenden ihre eingebetteten Grafiken über denselben direkten URL-Weg.
- Channel-DataVersion auf 75, Metadaten-Refreshmarker auf v47 und ImageEnhancer-Cachekennung auf v19 erhöht. Bannerfarben, Schrift und Geometrie bleiben unverändert.
- Gateway, parallele Sucharchitektur, 15-Sekunden-Schutzgrenze, 500-ms-Debounce und Lidarr-Herz-Übergabe bleiben unverändert.
- Paket enthält Quellcode. `Test-SMD605-Endpoint.ps1` prüft nach dem Emby-Neustart live alle 14 Endpunktressourcen auf HTTP 200, `image/png` und gültige PNG-Signatur. Ein echter Windows-.NET-Build und der abschließende Emby-/Client-Laufzeittest sind noch erforderlich.

## 6.0.4 – Bildprovider-Diagnose und Kachelbilder

- Übergeordnete „Über Smart Media Discovery“-Kachel mit eigener eingebetteter SMD-Grafik versehen; die ProviderId `SmdArtwork=about-smd` wird explizit mitgegeben und vom dynamischen Bildprovider aufgelöst.
- Quadratförmiger neutraler Fallback für `MediaType=Photo` ergänzt. Radarr-/Sonarr-Poster behalten den bestehenden Hochkant-Fallback. `HasImage(ImageType.Primary, 0)` schützt weiterhin echte Cover.
- Bildprovider protokolliert einmalig pro Element seine Aufrufe, empfangene ProviderIds, Basis-/Medientyp, Primary-Bildstatus und die ausgewählte Ressource. Der ImageEnhancer protokolliert die Durchläufe für Suchkacheln einschließlich erfolgreicher Bannerverarbeitung.
- Startdiagnose korrigiert: neun Hilfebilder werden als Sollwert geprüft statt sieben.
- Channel-DataVersion auf `74` erhöht; ImageEnhancer-Cachekennung angehoben, damit geänderte Bildpfade nicht an alten Caches hängen bleiben.
- Bestehende Bannerzeichnung/Farben, Kacheltexte, Sonarr-Hellblau, Lidarr-Detail-/Herzfunktion, Sucharchitektur, 15-Sekunden-Schutzgrenze und 500-ms-Debounce bleiben unverändert.
- Echte Build- und Emby-Laufzeitprüfung stehen noch aus; die neuen Logzeilen sind die Abnahmekriterien für den Praxistest.
- Korrektur des statischen 6.0.4-Prüfscripts: Zwei Fallback-Prüfungen hatten wegen eines fehlerhaften Suchstrings (fehlendes Anführungszeichen im ProviderId-Ausdruck) False-Negatives erzeugt. Die bereits vorhandenen Lidarr- und Benachrichtigungsmarkierungen werden jetzt korrekt erkannt; der Runtime-C#-Code wurde dafür nicht verändert.

## 6.0.3 – Lidarr-Herz-Fix, Cover-Fallback und einheitliche Plattformfarben

- Lidarr-Herz-Übergabe korrigiert: der JSON-Serializer verwendet für den Request-Payload den tatsächlichen Laufzeittyp (`LidarrArtistAdd`) statt `System.Object`. Kachelsuche und globaler Lidarr-Treffer nutzen denselben expliziten Herz-Übergabeweg.
- Gemeinsamer neutraler Cover-Fallback für Radarr-Filme, Sonarr-Serien, Lidarr-Künstler und Benachrichtigungseinträge, wenn kein Bild verfügbar ist. Der dynamische Bildanbieter wird nur dann unterstützt, wenn das Emby-Element noch kein Primary-Bild besitzt; vorhandene echte Cover aus Metadaten-/Bildanbietern bleiben dadurch unangetastet. Der Fallback dient als Bildfläche für das vorhandene Statusbanner.
- Einheitliche Plattformfarben in Suchlisten und Benachrichtigungen: Radarr orange, Sonarr hellblau, Lidarr grün. Die Bannertexte, Schriftart, Schriftgröße, Geometrie und Position bleiben unverändert.
- Enhancer- und Notification-Cache-Schlüssel aktualisiert; Channel-DataVersion auf `73` erhöht, damit vorhandene Kanalbilder neu angefordert und Statusbanner neu gerendert werden.
- Gateway-Wartezeit (15 Sekunden), 500-ms-Debounce, parallele Suchläufe und unabhängige Provider-Kanalaktualisierungen bleiben unverändert. Die beobachteten Suchzeiten werden nicht optimiert; sie bleiben Gegenstand des Praxistests nach vollständiger Initialisierung.
- Paket-/Assemblyversion auf `6.0.3` / `6.0.3.0` angehoben. Keine Änderung an Kacheltexten oder deren Typografie.

## 6.0.2 – Lidarr-Detailansicht, globale Suche und Badge-Farben

- Lidarr-Künstler werden als eigenständige Photo-Medieneinträge ausgegeben. Beim Öffnen erscheint eine Detailansicht mit Künstlerbild und Beschreibung; Emby behandelt den Treffer nicht mehr als MusicArtist-Ordner ohne Unterelemente. Der separate Lidarr-Kanal-Treffer kann dadurch zusätzlich zur Emby-Person in der globalen Suche erscheinen. Das native Herz-Favorisieren bleibt der einzige Auslöser der Lidarr-Übergabe.
- Die bewährte maximale SMD-Vorwartezeit von 15 Sekunden bleibt unverändert. Damit wird vermieden, dass die vorgeschaltete Abfrage von Radarr, Sonarr und Lidarr TV-Clients wie den Fire TV Stick zu lange blockiert. Langsame SMD-Läufe werden nach Freigabe der nativen Emby-Suche unabhängig im Hintergrund fortgesetzt. Keine automatische Übergabe.
- Badge-Farben: Radarr bleibt orange, Sonarr wird hellblau, Lidarr wird grün. Lidarr `L` und `NEU` verwenden denselben Grünton. Die Bannerform, Geometrie, Schrift und Position bleiben unverändert.
- MusicBrainz-IDs werden vor dem Lidarr-Bestandsvergleich kanonisiert (GUID-/URL-Formen); die Identitätsprüfung bleibt exakt und fällt bei vorhandener MBID nicht auf einen unscharfen Namensvergleich zurück.
- Datenquellen-Hilfe ergänzt Lidarr. Die globale Suche aktualisiert die getrennten Provider-Kanalzweige unabhängig voneinander; langsamere Dienste halten fertige Suchtreffer der anderen nicht zurück. Die vorhandene Musik-Hilfe-Kachel und der vorhandene Lidarr-Abschnitt in den Einstellungen bleiben bestehen; es werden keine doppelten Einträge angelegt.
- Channel-DataVersion auf `72` erhöht, damit die bisher als leere MusicArtist-Ordner gecachten Künstlerkarten und die Badge-Cover neu aufgebaut werden.
- Paket-/Assemblyversion auf `6.0.2` / `6.0.2.0` angehoben. Bestehende Radarr-/Sonarr-Verarbeitung und Benachrichtigungslogik bleiben unverändert.

## 6.0.1 – Lidarr / Musik

- Neue Hauptkachel **Musik** mit genau einer Unterkachel **Lidarr-Suche**.
- Künstler-Suche über den Sortierungstitel, analog zur bestehenden Radarr-Suche; die Treffer erscheinen in der Lidarr-Suchkachel.
- Lidarr-only Bestandsprüfung: gelbes **L** für vorhanden und gelbes **NEU** für nicht vorhanden. Keine Emby-Musikbibliotheksprüfung und kein E+L.
- Künstler werden ausschließlich über das Herz-Favorit-Symbol an Lidarr übergeben; die globale Suche löst keine Übergabe aus.
- Lidarr-URL/API-Key, Qualitätsprofil- und Root-Folder-Auswahl sowie API-Key-Löschfunktion in den Plugin-Einstellungen.
- Künstleraufträge integrieren sich in den bestehenden Benachrichtigungsverlauf: Künstler hinzugefügt, Download läuft, Download abgeschlossen.
- Neue Hilfe-Kachel **Musik**; Einstellungen-, globale-Suche- und Benachrichtigungsanleitungen aktualisiert.
- Channel-DataVersion auf 71 angehoben, um die neuen Musik-/Hilfeeinträge und Statuscover zu invalidieren.
- Produkt-/Paketversion `6.0.1`, Plugin-Assembly `6.0.1.0`.

## 6.0 – Definierter Versionssprung auf Basis des bestätigten 5.0.2-Stands

- Der vom Nutzer bestätigte Funktions- und Darstellungsstand aus 5.0.2 wird unverändert als SMD 6.0 geführt.
- Keine neue Funktion, keine Änderung an Film-/Serienlisten, gemischten MDBList-Listen, Bestandsabgleich, Radarr-/Sonarr-Übergabe, Herzfunktion, Suche, Benachrichtigungen oder Covergestaltung.
- Die einheitliche Farbzuordnung bleibt bestehen: Radarr/Film orange, Sonarr/Serie grün; `NEU` übernimmt die Farbe des Medientyps. Bannergeometrie und Benachrichtigungsdarstellung bleiben unverändert.
- Reine Versionsanpassung: Produkt-/Paketversion `6.0`, Assembly-/FileVersion `6.0.0.0`, User-Agent `SmartMediaDiscovery/6.0`.
- Channel-DataVersion und Cache-Schlüssel bleiben auf dem bestätigten 5.0.2-Stand, damit keine unnötige Cache-Neuerstellung ausgelöst wird.

## 5.0.2 – Einheitliche Radarr-/Sonarr-Farben

- Radarr-Kennzeichnungen (`R`, `E+R`, `R?`) sind jetzt durchgehend orange.
- Sonarr-Kennzeichnungen (`S`, `E+S`, `S?`) sind jetzt durchgehend grün.
- Das Banner `NEU` übernimmt die Farbe anhand des bereits erkannten Medientyps: Film orange, Serie grün. Das gilt in gemischten und in den jeweiligen reinen Listenbereichen.
- Bannergröße, Schriftart, Schriftgröße, Position, Abstände und Zeichenroutine wurden nicht verändert.
- Die Farben und Darstellung der Benachrichtigungen bleiben unverändert.
- Präsenz-Badge-Cache-Key aktualisiert und Channel-DataVersion auf 70 erhöht, damit bestehende Cover neu gerendert werden.
- Plugin-, Paket- und User-Agent-Version auf 5.0.2 / 5.0.2.0 angehoben.

## 5.0.1 FIX2 – MDBList-Parser korrigiert

- Das echte MDBList-Diagnoseergebnis zeigte HTTP 200 mit einem direkten JSON-Root-Array (`[{ id, mediatype, title, poster, rank, ... }]`). FIX1 erwartete fälschlich ein umschließendes Objekt mit `movies`/`shows`, weshalb keine Einträge erkannt wurden.
- Parser verarbeitet jetzt das direkte Array und wählt für jedes Element anhand des MDBList-Medientyps den bestehenden Film- oder Serienpfad.
- Posterextraktion unterstützt jetzt ebenfalls Root-Array-Einträge.
- Mixed-Cache-Key auf `unified-array/poster-v2` aktualisiert; Emby-Channel-DataVersion auf 69 erhöht, um leere FIX1-Caches zu invalidieren.
- Keine Änderung an den bestehenden Filmen-/Serienrubriken, globaler Suche, Herzfunktion oder Benachrichtigungen.

# Changelog – Smart Media Discovery

## 5.0.1 – Gemeinsame MDBList-Rubrik „Filme + Serien“

- Neue eigenständige Hauptkachel **Filme + Serien** mit separater Listenverwaltung und eigenem MDBList-Metadaten-/Seiten-Cache.
- Reine Film-, reine Serien- und gemischte Benutzerlisten werden unterstützt; der gemeinsame MDBList-Abruf verwendet `unified=true` und setzt die Einträge anhand ihrer MDBList-Rangfolge wieder zusammen.
- Film- und Serieneinträge werden ohne neue Bestands- oder Übergabelogik an die vorhandenen `CreateMovieItem()`- beziehungsweise `CreateSeriesItem()`-Pfade übergeben. Damit bleiben E+R/E+S, Bestandsabgleich, Coverdarstellung und Herz-Weiterleitung bei Radarr/Sonarr in den bestehenden Komponenten.
- Die bestehende Einstellungen-Anleitung erhält den neuen Abschnitt **MDBList – Filme + Serien**; im SMD-Hilfebereich wird die neue Anleitung **Filme + Serien** ergänzt.
- Keine zusätzliche Suche und keine zusätzliche Benachrichtigungsverwaltung; globale Suche, bestehende Film-/Seriensuchen und Benachrichtigungskachel bleiben unverändert.
- Neuer Navigationsbereich mit eigenen Emby-IDs; Channel-DataVersion auf 68 erhöht. Plugin-/Paketversion auf 5.0.1 / 5.0.1.0 angehoben.
- Bestehende Film- und Serienlisten-Einstellungen sowie deren Verarbeitungsclients bleiben unverändert.

## 5.0.0-RC1 – Dokumentations- und Release-Kandidat

- Vollständige Benutzeranleitungen für Einstellungen, Filme, Serien, globale Suche, Benachrichtigungen und technische Hinweise ergänzt.
- Die Anleitungen und die Datenquellenübersicht werden als sieben auswählbare Einträge in der bestehenden Kachel „Über Smart Media Discovery“ bereitgestellt.
- Die frühere Kachel „Datenquellen und Hinweise“ wird durch die verkürzte Kachel „Datenquellen“ ersetzt; dort stehen externe Quellen, Systemintegrationen und Projekttransparenz.
- Die technische Anleitung enthält Schritt-für-Schritt-Hinweise zum Erstellen der Radarr-, Sonarr- und optionalen Emby-API-Schlüssel.
- Die Benachrichtigungskachel beschreibt Film- und Serienaufträge. Der optionale Pop-up-Zugriff ohne Emby-API-Key bleibt abgeschaltet; die interne Historie bleibt unabhängig davon funktionsfähig.
- SMD-Plugin-, Paket- und User-Agent-Version auf 5.0.0-RC1 / 5.0.0.0 angehoben.
- Paketprüfung `Verify-Package.ps1` ergänzt, um fehlende oder unvollständige Dateien nach dem Entpacken vor dem Build zu erkennen.
- Bestehende 4.1.8-Funktionen bleiben erhalten. Individuelle Ports, gemischte Film-/Serienlisten und Lidarr bleiben ausdrücklich außerhalb des Umfangs.
- Keine funktionale Änderung an Radarr-/Sonarr-Übergabe, globaler Suche, Bestandsabgleich, MDBList, Wikidata, Trakt oder Benachrichtigungsüberwachung beabsichtigt.

## 4.1.8 – Einheitliche Coverproportionen und Live-Bestandsstatus

- Radarr- und Sonarr-Benachrichtigungsbanner verwenden dieselben proportionalen Abmessungen.
- Cacheversion v16 erzwingt einen Neuaufbau alter Film- und Seriencover.
- Bestandsstatus kann aus dem aktuellen Snapshot rekonstruiert werden, auch wenn ein altes Channel-Objekt nicht in der Item-ID-Registry liegt.
- Die 20er-Benachrichtigungshistorie und revisionsgebundene Benachrichtigungskacheln bleiben erhalten.
## 5.0.0-RC1 FIX2

- Fixed build accessibility of the embedded help formatter: `SmdHelpContent.ReadAndFormat` is now internal so `SmdHelpDocument.Content` can call it within the plugin assembly.
- No runtime behavior or existing Radarr/Sonarr/Search Gateway functionality changed.


## 5.0.0-RC1 FIX3 – Hilfe-Kacheln korrekt typisiert

- Hilfeartikel werden als Photo-Medieneinträge statt als Video/Movie ausgegeben. Dadurch startet Emby für die Dokumenttitel keine Film-Metadatensuche und ergänzt keine Schauspieler-/Cast-Bilder.
- Sieben eigens gestaltete lokale Hilfe-Cover werden über den vorhandenen `IDynamicImageProvider` bereitgestellt.
- Hilfe-Item-IDs wurden versioniert, damit Emby die zuvor falsch als Movie gecachten Einträge ersetzt.
- Channel-DataVersion auf 67 erhöht, um den alten Hilfe-Kachelcache beim nächsten Refresh zu invalidieren.
- Build-/Paketprüfung kontrolliert nun auch alle sieben Hilfe-Cover.
- Keine Änderungen an Radarr-/Sonarr-Suche, Übergabe, Bestandsabgleich, Benachrichtigungsmonitoring oder Search-Gateway-Verhalten.

## SMD Setup 0.3 – UI-Fix 1

- Paketprüfkarte vergrößert, damit der vollständige Button sichtbar bleibt.
- Aktionsbuttons leicht kompakter gestaltet und vertikale Abstände reduziert, um den unnötigen Scrollbalken im Aktionsbereich zu vermeiden.
- Statische Setup-Prüfung um eine Layoutkontrolle erweitert.
- Keine Änderungen an Installationsengine, Paketformat oder SMD-Plugin-Funktionen.
## SMD Setup – gesammelte Oberflächen- und Hinweisanpassungen

- Liveüberwachung des Emby-Prozesses im 2-Sekunden-Intervall; Aktionsschaltflächen werden ohne Neustart neu freigegeben oder gesperrt.
- Deaktivierte Aktionsschaltflächen verwenden einen eigenen kontrastreichen Textstil.
- Die Paketprüfungskarte erhält mehr Höhe; der Aktionsbereich wird kompakter, um unnötige Scrollleisten zu vermeiden.
- Neue Informationsseite zu Paketprüfung, Ports, Gateway, Firewall, `system.xml`, Sicherungen und Rollback.
- Nutzungsgrundsätze werden als vorläufige Zusammenfassung angezeigt; endgültige Copyright-Zuordnung, Lizenzfassung und Drittanbieterhinweise bleiben Release-Aufgaben.
