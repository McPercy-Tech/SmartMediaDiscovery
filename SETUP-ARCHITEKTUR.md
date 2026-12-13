# Architektur: Smart Media Discovery und SMD Setup

## Ziel

Smart Media Discovery (SMD) und das Installationsprogramm sind zwei getrennte Programme mit getrennten Aufgaben. Beide Quellbereiche bleiben im selben offenen Projektverzeichnis, damit Anwender und Entwickler jede Datei nachvollziehen und selbst bauen können.

### Programm A – Smart Media Discovery

- Plugin-Quellcode unter `src/`
- Gateway-Quellcode unter `gateway/`
- Artworks und integrierte Funktionsdokumentation
- täglicher Entwicklungsweg über `Build-And-Install.ps1`

### Programm B – SMD Setup

- eigenständiger Quellcode unter `setup/SMD.Setup/`
- eigenständige Windows-x64-Anwendung auf Basis von .NET 10 Windows Forms
- Self-contained Single-File-Veröffentlichung als `SMD-Setup.exe`
- keine Referenz auf SMD-Quellcode, Plugin-/Gateway-Projektdateien oder deren Build-Ausgaben
- erhält SMD-Dateien ausschließlich über das separat geprüfte Release-Paket
- benötigt beim Anwender weder .NET SDK noch zusätzliche .NET Runtime oder PowerShell

Das .NET SDK 10 oder neuer wird nur auf Entwicklungsrechnern benötigt, die SMD oder SMD Setup aus dem Quellcode bauen.

## Eine gemeinsame Installationsengine – vier Aktionen

Die Benutzeroberfläche bietet vier Aktionen:

1. **Installieren:** neue SMD-Installation, Erkennung des bisherigen Emby-HTTP-Ports, Auswahl eines freien internen Backend-Ports, Sicherungen und Rollback.
2. **Aktualisieren:** bestehende SMD-Version durch ein neueres Paket ersetzen; gespeicherte Portmigration und Plugin-Konfiguration bleiben erhalten.
3. **Reparieren:** Dateien derselben installierten Paketversion aus dem verifizierten Paket wiederherstellen.
4. **Deinstallieren:** SMD-Plugin, private native Laufzeit und Gateway entfernen, ursprüngliche HTTP-/Proxy-/UPnP-Werte wiederherstellen und die SMD-Firewallregeln nach Wahl des Anwenders entfernen oder beibehalten.

Installieren, Aktualisieren und Reparieren verwenden denselben `InstallerEngine.Deploy`-Ablauf. Gemeinsame Funktionen für Paketauswertung, Portplanung, Staging, Sicherung, Dateikopie, Hashprüfung und Rollback werden nur einmal gepflegt. Deinstallieren nutzt dieselben Pfad-, Port-, Protokollierungs- und Firewall-Helfer.

Vor Änderungen wird Emby auf einen beendeten Prozess geprüft. Das Paket wird vollständig validiert und in einen temporären Ordner entpackt. Manifestdateien werden vor der Installation auf Länge und SHA-256 geprüft; nach der Bereitstellung werden alle Manifestdateien am Ziel erneut verglichen. Die Emby-`PublicPort`-Einstellung wird nicht geändert. Die Firewallverwaltung erfolgt über die Windows-Firewall-COM-Schnittstelle; nur diese Änderung löst eine UAC-Bestätigung aus.

Vorhandene Plugin-/Gatewaydateien und `system.xml` werden gesichert. Schlägt eine Bereitstellung fehl, werden die zuvor gespeicherten Dateien und Emby-Werte zurückgespielt. Beim Deinstallieren werden Plugin-DLL, private native Laufzeit, Gateway und Portdateien als Sicherheitskopien verschoben. Die Plugin-Konfiguration und API-Schlüssel bleiben standardmäßig erhalten. Bei der Deinstallation kann der Anwender alternativ die eindeutig erkannten SMD-Konfigurationsdateien nach Anzeige der konkreten Pfade und einer zusätzlichen Bestätigung gezielt löschen lassen; der gesamte Emby-Konfigurationsordner wird niemals gelöscht. Die gemeinsam genutzte `SkiaSharp.dll` im Plugin-Ordner bleibt bestehen.

## Austauschbares Release-Paket

Das Anwender-Release besteht aus:

```text
SMD-Setup.exe
SMD-Package.zip
INSTALLATIONSANLEITUNG.md
LICENSE.md
THIRD-PARTY-NOTICES.md
ThirdPartyNotices/dotnet/LICENSE.txt
ThirdPartyNotices/dotnet/ThirdPartyNotices.txt
```

`SMD-Setup.exe` ist der Installationsmanager. `SMD-Package.zip` enthält die konkrete SMD-Version. Die Setup-Anwendung sucht `SMD-Package.zip` zuerst neben sich und danach im Unterordner `Release`. So kann die EXE im Projekt-Hauptverzeichnis liegen, während das Release-Paket weiter unter `Release` abgelegt wird. Bei der separaten Weitergabe können beide Dateien auch nebeneinander liegen. Anschließend validiert das Setup Manifest, Pfade, Dateigrößen und SHA-256-Prüfsummen. Zusätzlich verlangt der Paketvalidator die SMD-Lizenz, Drittanbieter-Hinweise, Installationsanleitung und Microsoft-.NET-Runtime-Hinweise im ZIP.

Bei einem reinen SMD-Bugfix ist die Setup-Engine funktional weiterverwendbar, solange das Paket-Schema kompatibel bleibt. Die sichtbare SMD-Version wird zur Laufzeit aus dem `productVersion`-Feld von `manifest.json` in der gefundenen `SMD-Package.zip` gelesen und im Systemcheck direkt unter den erkannten Gateway-/Emby-Ports angezeigt. Die Setup-EXE enthält keine fest codierte SMD-Pluginversion. Ein neuer Paketstand aktualisiert die Anzeige daher automatisch; `Build-Setup.ps1` ist nur nach Änderungen am Setup-Quellcode erneut auszuführen.

## Entwicklungs- und Release-Wege

1. **Schneller Entwicklungstest:** `Build-And-Install.ps1` baut Plugin/Gateway und installiert direkt in die lokale Emby-Installation. Dieser bestehende Weg bleibt für tägliche Tests erhalten.
2. **SMD-Release-Paket:** `Build-ReleasePackage.ps1` baut Plugin/Gateway und erstellt nur `Release/SMD-Package.zip`.
3. **Setup-Release:** `Build-Setup.ps1` baut `SMD-Setup.exe` und legt sie direkt im Projekt-Hauptverzeichnis ab. Eine alte Kopie in `Release` wird entfernt. `Build-ReleasePackage.ps1` erstellt `Release/SMD-Package.zip`; die Setup-EXE erkennt diesen Pfad automatisch. Für die Anwenderweitergabe werden beide Dateien nebeneinander kopiert.
4. **Gesamtprüfung:** `01_Test.bat` und `Test-SMD.ps1` prüfen Projektstruktur, SMD-Portlogik und Setup-Quellstruktur. Diese statischen Prüfungen ersetzen keinen Windows-Build oder Emby-Laufzeittest.

## Paketstruktur

```text
SMD-Package.zip
  manifest.json
  payload/
    plugin/
      SmartMediaDiscovery.ChannelPoC.dll
      SkiaSharp.dll
    native/x64/
      libSkiaSharp.dll
    gateway/
      SMD.SearchGateway.exe
      appsettings.json
      weitere Publish-Dateien, falls vorhanden
```

Das Manifest listet jede Nutzdatei mit relativem Pfad, Länge und SHA-256-Hash.

## Status von SMD 7.0.0.12 und SMD Setup 0.4.1

SMD 7.0.0.12 ergänzt die Wikidata-Filmlisten um Statusbanner auch dann, wenn weder ein Wikidata-Plakat noch ein echtes Emby-Primary-Bild verfügbar ist. In diesem Fall liefert SMD eine vollständig transparente Bildfläche; der vorhandene ImageEnhancer zeichnet darauf ausschließlich das passende Statusbanner. Ein sichtbares SMD-Logo, Ersatzposter oder Szenenbild wird nicht eingesetzt. Sobald Emby ein echtes Primary-Bild gespeichert hat, wird dieses regulär mit dem Statusbanner verwendet.

Bereits gespeicherte Wikidata-Filmitems ohne Quellposter fordern einen gezielten Emby-Metadata-FullRefresh und zusätzlich einen Image-FullRefresh an. MDBList- und Serien-Refreshverhalten bleiben davon getrennt. Die Provider-Abschlusskontrolle bewertet eine transparente Statusfläche ausdrücklich nicht als echtes Filmcover. Die drei Kindkacheln unter „Sonstige Listen“ erhalten weiterhin kein festes Artwork; die Elternkachel behält ihr SMD-Logo.

Die Produkt-, Paket- und Plugin-Assemblyversion ist 7.0.0.12. Channel-DataVersion 87, Artwork-URL-Revision 611 und ImageEnhancer-Cachekennung v22 sorgen für den gezielten Neuaufbau der betroffenen Inhalte. MDBList-Film-Metadatenmarker v4, MDBList-Serienmarker metadata-refresh-mdblist-series-v3, Wikidata-Filmmarker metadata-refresh-wikidata-v1, Gateway 0.9.0 und SMD Setup 0.4.1 bleiben eigenständig versioniert.

Die aktualisierten Build-Artefakte `Release/SMD-Package.zip` und `SMD-Setup.exe` für SMD 7.0.0.12 liegen im Repository; sie wurden im Build-Commit von `Bench-7.0.0.12` erstellt und unverändert nach `main` übernommen. Vor der Freigabe sind ihre Versionsangaben und Paketprüfungen zu bestätigen. Regressionstest, Installation und Emby-Laufzeittest auf dem Zielsystem stehen weiterhin aus. `01_Test.bat` startet den kombinierten Test- und Buildlauf; `02_Install.bat` startet die Installation.

## Oberfläche und Transparenz

Das Setup überwacht den Emby-Prozess während der geöffneten Sitzung automatisch im 2-Sekunden-Intervall. Wartungsaktionen werden bei laufendem Emby gesperrt und nach dem Beenden automatisch neu bewertet. Die Oberfläche verwendet für deaktivierte Aktionen einen kontrastreichen Textstil.

Die Schaltfläche „Info & Hinweise“ erläutert Paketprüfung, Gateway-/Backend-Ports, Firewallregeln, Änderungen an Embys system.xml, Sicherungs- und Rollback-Verhalten, Systemvoraussetzungen und Nutzungsbedingungen. Der separate Firewall-Dialog erklärt vor einer möglichen UAC-Abfrage die automatische oder manuelle Firewallverwaltung. Der interne Backend-Port wird ausdrücklich als ausschließlich lokal und nicht für LAN, Internet oder Routerweiterleitung bestimmt beschrieben.


## SMD Setup 0.4.1 – Abschlussarbeiten

- Ein verständlicher Firewall-Dialog wird vor einer möglichen UAC-Abfrage angezeigt. Der Benutzer kann automatische Firewalländerungen wählen oder ohne diese Änderungen fortfahren.
- Der Gateway-Client-Port wird als Netzwerkzugang freigegeben. Der Backend-Port bleibt ausschließlich für lokale Kommunikation zwischen Gateway und Emby auf demselben PC vorgesehen, wird eingehend blockiert und darf nicht im Router weitergeleitet werden.
- Bei der Deinstallation kann der Anwender standardmäßig seine Konfiguration behalten oder nach Dateipfad-Anzeige und zusätzlicher Warnung ausschließlich eindeutig erkannte SMD-Konfigurationsdateien löschen.
- Die Lizenz- und Drittanbieterdateien werden zusammen mit dem Release bereitgestellt.


## Update-Schutz für gemeinsame Skia-Laufzeiten (Setup 0.4.1 / SMD 7.0.0.12)

Die verwaltete und native SkiaSharp-2.88.9-Laufzeit wird beim Update anhand ihrer SHA-256-Prüfsumme mit dem Paket verglichen. Ist die Datei bereits identisch, bleibt sie unangetastet. Nur bei einer Abweichung wird vor jeder Installationsänderung ein exklusiver Schreibzugriff geprüft. Ist die Datei noch durch einen anderen Prozess geöffnet, bricht das Setup bereits vor Backups, Plugin-Kopien oder Portänderungen mit einer verständlichen Meldung ab. Der Dateiaustausch und die Wiederherstellung erfolgen über temporäre Dateien im Zielverzeichnis und atomare Dateisystemoperationen.
