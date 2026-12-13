# SMD – Regressionstest- und Abnahmeplan

Die technische Prüfung hat einen einzigen Einstieg: **`Test-SMD.ps1`**. Sie ist versionsneutral und liest die aktuelle Produktversion aus den Projekt- und Paketdateien. `01_Test.bat` startet den empfohlenen kombinierten Prüflauf mit `Test-SMD.ps1 -Build`; dadurch werden neben den Regressionen auch alle vier Projekte kompiliert und die MDBList-Paginierungs-Laufzeittests ausgeführt. Eine Installation erfolgt dabei nicht. Ein direkter Aufruf von `Test-SMD.ps1` ohne Schalter bleibt read-only und kompiliert nicht. Es werden keine Testskripte pro Entwicklungsnummer mehr angelegt.

## Automatische Prüfbereiche

- **Umgebung und Paket:** Windows-/PowerShell-Voraussetzungen, Pflichtdateien, UTF-8-BOM, Assets und Paketstruktur.
- **Git-Logupload:** isolierter Commit auf dem aktuellen GitHub-Zielbranch; Git-stdout und Git-stderr werden direkt über `System.Diagnostics.Process` gelesen. Die Original-Emby-Logdatei wird mit `hash-object` als Git-Blob übernommen und per `update-index --cacheinfo` ausschließlich in den temporären Index eingetragen. Das lokale Arbeitsverzeichnis darf dadurch nicht verändert oder verschmutzt werden; GitHub Desktop muss anschließend normal pullen können.
- **Versionen:** Projektversion, AssemblyVersion, FileVersion, InformationalVersion, Paketversion und Buildskripte müssen übereinstimmen.
- **Emby-Integration:** SMD-Plugin-Thumbnail, Kanalbanner, Primary-/Thumb-/Bannerbild und keine zusätzlichen Root-Ordner in der globalen Seitenleiste.
- **Channel-Refresh:** Fingerprint-basierte DateModified-Stabilisierung; unveränderte Items behalten ihren Zeitstempel, geänderte Items erhalten einen neuen.
- **MDBList-Vollständigkeit:** Film-, Serien- und Mischlisten werden vor der Channelantwort vollständig aggregiert; maximal 1.000 Datensätze je API-Antwort, keine künstliche Gesamtgrenze. Fortsetzung über X-Has-More, Fallback bei fehlendem Header, Rohdatensatz-/Parseanzahl, stabile Identitäten und Seitenduplikate werden geprüft. Emby erhält die vollständige Liste in einer Antwort ohne sichtbare 100er-Seiten.
- **Gemischte MDBList-Robustheit:** Nullwerte in numerischen API-Feldern (ID, Rang und Jahresangaben) dürfen die Deserialisierung der gesamten Liste nicht abbrechen; Einträge ohne externe IDs oder MDBList-ID erhalten eine stabile Titel-/Jahr-Identität.
- **Wikidata-Discovery:** „Neue Filme“ und „Demnächst“ filtern Datensätze ohne de/en-Titel vor dem 100er-Seitenlimit, damit ungültige Zeilen nicht die Seite verkürzen. Cache- und Channel-Datenversionen müssen bei dieser Änderung invalidiert sein.
- **MDBList, Wikidata und Emby-Metadaten:** Film-, Serien- und Mischlisten ignorieren API-Beschreibungen. Die drei Wikidata-Filmkategorien behalten Wikidata nur als Kandidatenquelle und übergeben keine Wikidata-Kurzbeschreibung als `Overview`. MDBList-Film-/Serienitems und Wikidata-Filmitems verwenden dieselbe Emby-Provider-Refresh-State-Machine, Providerqueue, Abschlusskontrolle und Retry-Backoff. Wikidata-Filmitems erhalten einen eigenen Marker-Namensraum und getrennte ChannelItem-Identitäten pro Kategorie; bestehende `metadata-refresh-v48`-Marker dürfen den ersten Providerimport nicht unterdrücken. Die Emby-Provideroptionen-Probe vergleicht für ein gespeichertes Film- und Serienitem die tatsächlich verfügbaren Optionen des Items und seines Channel-Parents; sie ermittelt aktivierte Metadaten- und Bildprovider ohne Datenänderungen. Eine nicht vorhandene Emby-API für Standardoptionen wird nicht aufgerufen. Jeder eigenständige Listeneintrag behält seine eigene Listen-ID und darf neben Einträgen desselben Werks in anderen Listen bestehen bleiben. Neue Items werden initial durch Emby importiert; bereits gespeicherte Items mit fehlender Overview werden gezielt über `IProviderManager.QueueRefresh` und Metadata-`FullRefresh` angefordert. Nur bei Wikidata-Filmen ohne P3383-Poster und ohne echtes Emby-Primary wird zusätzlich Image-`FullRefresh` angefordert; MDBList und Serien erhalten dadurch keinen zusätzlichen Bildrefresh. `ReplaceAllMetadata=false` verhindert den pauschalen Metadatenersatz. Bereits laufende/eingereihte Jobs werden erkannt. Erfolg erfordert eine nicht leere Overview und `DateLastRefreshed` nach dem Marker; für Wikidata ohne Quellposter zusätzlich ein echtes, nicht transparentes Primary-Bild. Die transparente Status-Bildfläche zählt nicht als Poster. Retry-Abstände: 1 Stunde, 3 Stunden, 12 Stunden und danach maximal alle 24 Stunden.
- **Setup:** vier Wartungsaktionen, Paketmanifest, SHA-256, Staging, Emby-Prozessprüfung, atomarer Austausch, Rollback, Firewall-Alternative und Konfigurationserhalt.

Die Strukturprüfungen sichern wichtige Verträge zwischen Komponenten ab, behaupten aber keinen vollständigen Emby-Laufzeittest.

## Automatisierte Laufzeittests der Aggregationshilfe

`tests/MDBListPagination.Tests` wird beim optionalen `Test-SMD.ps1 -Build` mitkompiliert und ausgeführt. Geprüft werden 250, 500, 1.000, 1.001 und 2.500 Einträge, API-Offsets/Reihenfolge, fehlender X-Has-More-Header mit leerer Abschlussseite sowie fail-closed bei Duplikaten, unvollständiger Zuordnung und angekündigter leerer Folgeseite.

## Zielsystem-Abnahme für Emby-Metadaten von MDBList und Wikidata

- Für „Neue Filme“, „Bekannte Filme“ und „Demnächst“ verifizieren, dass Wikidata nur Kandidaten/IDs und ein zulässiges P3383-Poster liefert; `ChannelItemInfo.Overview` bleibt null.
- Prüfen, dass Emby die TMDb-/IMDb-IDs an seine konfigurierten Metadaten- und Bildanbieter übergibt und Beschreibungen sowie fehlende Poster selbst beschafft.
- Bereits gespeicherte Wikidata-ChannelItems müssen über die Providerqueue aktualisiert werden; neue oder noch nicht gespeicherte Items müssen über den normalen Emby-Channelimport mit `ForceUpdate` starten. Ein zusätzlicher Image-`FullRefresh` ist nur bei Wikidata-Filmen ohne P3383 und ohne vorhandenes Emby-Primary zulässig; MDBList- und Serienpfade dürfen dadurch keinen zusätzlichen Bildrefresh erhalten.
- Im Log für Wikidata-Items `SMD-WIKIDATA-METADATA-ITEM`, `SMD-METADATA-PROVIDER-QUEUE` und `SMD-METADATA-RETRY` prüfen. Erfolgsmarker erst nach abgeschlossenem Providerrefresh und nicht leerer Emby-Overview; ohne Quellposter zusätzlich erst nach echtem Primary-Cover. Bei diesem Fall muss die Queue `ImageMode=FullRefresh` protokollieren.
- Fehlende Overviews müssen denselben Backoff wie MDBList verwenden: 1 Stunde, 3 Stunden, 12 Stunden und danach maximal alle 24 Stunden.
- Ein erneuter Channel-Refresh darf keine Wikidata-Kurzbeschreibung in Embys Overview zurückschreiben.

## Zielsystem-Abnahme für Statusbanner ohne Filmcover

- Einen Film aus „Neue Filme“, „Bekannte Filme“ oder „Demnächst“ ohne P3383 und ohne vorhandenes Emby-Primary auswählen, dessen Status in Radarr/Emby eindeutig E, R oder E+R ist.
- Im Log müssen `SMD-DISCOVERY-STATUS-CANVAS`, `SMD-STATUS-CANVAS` und anschließend `SMD-IMAGE-ENHANCER: Suchkachel-Banner erfolgreich gerendert` mit `StatusOnlyCanvas=True` und korrekter Quelle/Badge erscheinen.
- Das resultierende Bild muss bis auf das Statusbanner vollständig transparent sein: kein sichtbares SMD-Logo, kein Ersatzposter und kein P18-Szenenbild.
- Sobald Emby einen echten Poster-Primary speichert, muss der Statuscanvas nicht mehr als Coverersatz verwendet werden; anschließend wird das echte Cover mit demselben Statusbanner angezeigt.
- Gegenprobe: Ein Item mit vorhandenem Primary (z. B. Wicker mit vorhandenem Primary-Bild) darf keinen Statuscanvas erhalten; es muss wie bisher sein echtes Cover mit Banner behalten.

## Zielsystem-Abnahme für vollständige MDBList-Listen

- Eine Film-, eine Serien- und eine gemischte Liste mit mindestens 250 bzw. 500 Einträgen testen.
- Eine Liste mit mehr als 1.000 Einträgen testen und die API-Seitenzahl / Reihenfolge über die Seitengrenze kontrollieren.
- Im Emby-Log müssen die vollständige Zahl der aggregierten Einträge und dieselbe Zahl zurückgegebener ChannelItems erscheinen.
- Die Emby-Overview-Beschaffung, Provider-IDs, Marker, Queue und Retryintervalle müssen dem bewährten gemeinsamen Emby-Providerpfad entsprechen.

## Optionale Prüfungen

`Test-SMD.ps1 -Build` (auch durch `01_Test.bat` verwendet) kompiliert Plugin, Gateway, Setup und das Paginierungstestprojekt mit dem installierten .NET SDK 10 oder neuer und führt anschließend die Paginierungs-Laufzeittests aus. Es installiert nichts.

`Test-SMD.ps1 -Live` prüft das lokale SMD-Gateway anhand der installierten Portkonfiguration sowie die PNG-Artwork-Endpunkte des laufenden Emby-Backends.

## Manuelle Emby-Abnahme

- [ ] Emby lädt die aktuelle Plugin-Assembly ohne Fehler.
- [ ] Smart Media Discovery ist als eigener Einstieg erreichbar.
- [ ] Die SMD-Rootordner werden nicht einzeln in der globalen linken Seitenleiste angezeigt.
- [ ] Pluginverwaltung und Hauptfenster zeigen das SMD-Banner.
- [ ] Filme, Serien, gemischte Listen, Musik, Benachrichtigungen und globale Suche sind erreichbar.
- [ ] Im Emby-Log erscheinen `SMD-EMBY-PROVIDER-OPTIONS-PROBE`-Einträge für ein Film- und ein Serienitem; Item- und Channel-Optionen samt Providerlisten werden verglichen.
- [ ] MDBList-Film- und Serien-Items werden durch Embys eigene Metadatenanbieter aktualisiert.
- [ ] Bereits gespeicherte MDBList-Items erscheinen in Embys Provider-Refresh-Queue; neue Items werden zunächst normal importiert.
- [ ] Ein nach 15 Minuten nicht mehr aktiver/eingereihter pending-Auftrag wird erneut angefordert, ohne den Providerfehlversuchszähler zu erhöhen.
- [ ] Ein aktiver/eingereihter Auftrag wird nicht dupliziert; neue Retries setzen in diesem Fall einen pending-Marker, vorhandene pending-Marker behalten ihren Zeitstempel. Ein nicht lesbarer Queue-Status blockiert fail-closed weitere Anforderungen.
- [ ] Ein abgeschlossener Providerrefresh ohne Overview setzt den Marker auf failed und startet erst dann den Backoff.
- [ ] Ein bestehender Beschreibungstext wird bei `ReplaceAllMetadata=false` nicht pauschal gelöscht.
- [ ] Ein pending-Marker wird erst nach gespeichertem Providerrefresh und nicht leerer Overview auf Erfolg gesetzt.
- [ ] Fehlende Overviews werden nach dem gestaffelten Retryfenster (1h, 3h, 12h, danach höchstens 24h) erneut angefordert, ohne dass ein erfolgloser Versuch als Erfolg markiert wird.
- [ ] Erfolgsmarker werden erst gesetzt, wenn Emby eine nicht leere Overview im gespeicherten ChannelItem bereitstellt.
- [ ] Deutsche Beschreibungen kommen aus Embys konfigurierten Anbietern, wenn diese eine deutsche Übersetzung bereitstellen.
- [ ] Ein erneuter Channel-Refresh überschreibt Embys gespeicherte Overview nicht mit MDBList-Text.
- [ ] Ein englischer Provider-Fallback bleibt möglich, wenn kein deutscher Text geliefert wird.
- [ ] Gateway, Poster, Radarr-/Sonarr-Bestandslogik und Benachrichtigungen bleiben funktionsfähig.

## Ergebnisregeln

- Ein fehlgeschlagener Test blockiert Build und Installation.
- Übersprungene optionale Prüfungen werden separat ausgewiesen und nicht als bestanden gezählt.
- Ein bestandener Standardlauf bedeutet nicht, dass Plugin/Gateway/Setup kompiliert oder Emby live geprüft wurden.
- Eine Freigabe erfolgt erst nach Build und manueller Emby-Abnahme.
