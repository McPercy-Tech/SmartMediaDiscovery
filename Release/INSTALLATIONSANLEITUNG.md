# Smart Media Discovery 7.0.0.11
## Installations- und Bedienungsanleitung – SMD Setup 0.4.1

## 1. Was gehört zum Release?

Nach den beiden Build-Skripten sieht die Entwicklungs-/Projektstruktur so aus:

```text
SmartMediaDiscovery_7.0.0.11\
  SMD-Setup.exe                 ← direkt im Hauptverzeichnis
  Release\
    SMD-Package.zip             ← fertiges Installationspaket
    INSTALLATIONSANLEITUNG.md
    LICENSE.md
    THIRD-PARTY-NOTICES.md
    ThirdPartyNotices\
      dotnet\
        LICENSE.txt
        ThirdPartyNotices.txt
```

`SMD-Setup.exe` liegt bewusst direkt im Projekt-Hauptverzeichnis. `SMD-Package.zip` wird weiterhin im Ordner `Release` erstellt. Das Setup sucht zuerst neben der EXE und anschließend automatisch in `Release`. Für die Weitergabe an Anwender können EXE und ZIP einfach in denselben separaten Release-Ordner gelegt werden. Das Setup benötigt beim Anwender weder PowerShell noch ein installiertes .NET SDK oder eine separat installierte .NET-Runtime.

## 2. Voraussetzungen

- Windows 10 oder Windows 11, jeweils 64 Bit.
- Emby Server 4.10.0 oder neuer.
- Zugriff auf das Windows-Benutzerkonto, unter dem Emby installiert ist.
- Für automatische Windows-Firewalländerungen: Zustimmung zur anschließenden Windows-Sicherheitsabfrage (UAC). Alternativ kann die Firewall später manuell eingerichtet werden.

Vor einer Installation, Aktualisierung, Reparatur oder Deinstallation muss Emby vollständig beendet sein. SMD Setup überwacht den Emby-Prozess automatisch und gibt die Aktionen frei, sobald Emby beendet ist. Wird Emby wieder gestartet, werden die Aktionen erneut gesperrt.

## 3. Installation starten

1. Im Projektordner liegt `SMD-Setup.exe`; das Paket liegt nach dem Build unter `Release\SMD-Package.zip`.
2. `SMD-Setup.exe` starten. Das Paket wird automatisch gefunden. Für eine separate Weitergabe beide Dateien nebeneinander in einen Ordner legen.
3. Im Bereich „Paketprüfung“ auf **Paket prüfen** klicken. Das Setup prüft das Manifest, die Dateigrößen und alle SHA-256-Prüfsummen.
4. Emby vollständig beenden. Die Liveanzeige im Setup muss den beendeten Zustand melden.
5. **Neu installieren** auswählen und die Zusammenfassung bestätigen.
6. Den anschließend angezeigten Firewall-Dialog lesen und eine der beiden Möglichkeiten wählen (siehe Abschnitt 4).
7. Warten, bis das Setup den erfolgreichen Abschluss meldet.
8. Emby starten und die SMD-Funktionen prüfen.

Das Setup erstellt Sicherungen der betroffenen Dateien und der ursprünglichen Emby-Port-/Proxy-/UPnP-Werte. Die Setup-Protokolle liegen unter `%LOCALAPPDATA%\SmartMediaDiscovery\Setup\logs`.

## 4. Windows-Firewall und Administratorrechte

Vor einer möglichen Windows-Sicherheitsabfrage erklärt SMD Setup genau, welche Regeln eingerichtet werden.

### Automatisch einrichten (empfohlen)

Das Setup richtet zwei eingehende TCP-Regeln ein:

- **Gateway-Client-Port erlauben** (bei einer üblichen Emby-Standardinstallation häufig TCP 8096): Andere Geräte im Heimnetz erreichen Emby und die SMD-Funktionen über diesen Port. SMD übernimmt bei einer Neuinstallation den tatsächlich in Emby eingestellten lokalen HTTP-Port. Wenn ein externer Zugriff bereits über den Router eingerichtet ist, muss dieser ebenfalls auf den Gateway-Client-Port zeigen.
- **Internen Backend-Port sperren** (standardmäßig ab TCP 8097): Dieser Port ist ausschließlich für die Kommunikation zwischen dem SMD Gateway und Emby auf demselben PC bestimmt. SMD sucht ab 8097 den ersten freien Port. Ist 8097 belegt, wird automatisch der nächste freie Port verwendet. Die Windows-Firewall blockiert direkte eingehende Verbindungen auf diesen Port. Für den Backend-Port wird keine FRITZ!Box- oder Routerfreigabe eingerichtet. Leite diesen Port niemals im Router weiter.

Nur für diese automatischen Firewalländerungen sind Administratorrechte erforderlich. Nach Auswahl der automatischen Einrichtung zeigt Windows seine Sicherheitsabfrage.

### Ohne automatische Firewall-Einrichtung fortfahren

Die SMD-Installation wird auch ohne automatische Firewalländerung fortgesetzt. Die Windows-Firewall bleibt dann unverändert. Du musst die Regeln später selbst einrichten:

- eingehende TCP-Verbindungen zum Gateway-Client-Port erlauben;
- direkte eingehende TCP-Verbindungen zum internen Backend-Port blockieren.

Bis diese Regeln eingerichtet sind, können andere Emby-Clients SMD möglicherweise nicht vollständig erreichen; insbesondere die globale Suche kann eingeschränkt sein. Der Backend-Port bleibt ausschließlich lokal und darf nicht im Router freigegeben werden.

Die Router-/FRITZ!Box-Portweiterleitung ist eine separate Einstellung. Falls externer Zugriff benötigt wird, muss der öffentliche Emby-Port auf den lokalen Gateway-Client-Port zeigen. Das Setup verändert keine Routereinstellungen.

## 5. Aktualisieren

1. Neue `SMD-Package.zip` in `Release` ablegen und die bisherige Paketdatei ersetzen (oder neben die EXE legen; dieser Speicherort hat Vorrang).
2. Emby beenden und warten, bis der Setup-Status dies meldet.
3. Paketprüfung ausführen.
4. **Aktualisieren** auswählen und die Zusammenfassung lesen.
5. Firewalldialog auswählen. Bei einer bestehenden korrekten Firewallkonfiguration die automatische Einrichtung beibehalten, damit Regeln geprüft bzw. aktualisiert werden.
6. Nach erfolgreicher Aktualisierung Emby starten und die Funktionen prüfen.

Das Setup übernimmt das gespeicherte Gateway-/Backend-Portpaar und lässt vorhandene SMD-Plugin-Konfiguration, API-Schlüssel und Listen unangetastet.

## 6. Reparieren

Die Funktion **Reparieren** stellt die Dateien der bereits installierten SMD-Version aus dem geprüften Paket wieder her. Das Paket muss dieselbe Version wie die installierte SMD-Version enthalten. Eine andere Version wird nicht als Reparatur akzeptiert; dafür ist **Aktualisieren** vorgesehen.

Emby muss beendet sein. Das Setup übernimmt das gespeicherte Portpaar. Plugin-Konfiguration und API-Schlüssel bleiben erhalten.

## 7. Deinstallieren und Umgang mit Einstellungen

1. Emby vollständig beenden.
2. **Deinstallieren** auswählen.
3. Im Dialog „Was soll mit deinen SMD-Einstellungen geschehen?“ entscheiden:

   - **Einstellungen behalten (Standard):** Radarr-, Sonarr- und Lidarr-Verbindungen, API-Schlüssel sowie MDBList-URLs und Listen bleiben für eine spätere Neuinstallation erhalten.
   - **SMD-Einstellungen und API-Schlüssel ebenfalls löschen:** Diese Option entfernt nur die vom Setup eindeutig erkannten SMD-Konfigurationsdateien. Vorher werden die konkreten Dateipfade angezeigt und es erscheint eine zusätzliche Sicherheitsabfrage. Wenn keine SMD-Datei sicher erkannt wird, steht die Löschoption nicht zur Verfügung.

4. Im Firewalldialog entscheiden, ob die SMD-Firewallregeln automatisch entfernt oder beibehalten werden sollen.
5. Deinstallation bestätigen und den Abschlussdialog lesen.

Die SMD-Konfiguration liegt im Emby-Programmverzeichnis typischerweise unter `programdata\configurations`. Der vollständige Pfad wird im Deinstallationsdialog angezeigt. Das Setup löscht niemals den gesamten Emby-Konfigurationsordner. Die normale Dateilöschung ist kein sicheres Überschreiben des Datenträgers.

Bei der Deinstallation werden SMD-Plugin, private native SMD-Laufzeit und Gateway entfernt und als Sicherheitskopien behalten. Die gemeinsam genutzte `SkiaSharp.dll` im Emby-Pluginordner bleibt erhalten. Die ursprünglichen HTTP-, Proxy- und UPnP-Werte aus Embys `system.xml` werden zurückgestellt; `PublicPort` bleibt unverändert. Wenn die automatische Firewall-Entfernung abgewählt oder von Windows abgelehnt wird, bleiben die Regeln bestehen und müssen gegebenenfalls manuell entfernt werden.

## 8. Technische Hinweise und Sicherheit

### Hinweis zu Virenschutz und digitaler Signatur

Es kann vorkommen, dass Windows Defender SmartScreen oder andere Virenschutzprogramme `SMD-Setup.exe` als unbekannte oder möglicherweise unerwünschte Anwendung melden. Das kann daran liegen, dass die Setup-Datei nicht digital signiert ist und als Hobbyprojekt nur eine geringe Verbreitung hat.

Auf eine kostenpflichtige digitale Signatur wurde bei diesem privaten Projekt bewusst verzichtet. Eine Warnung bedeutet nicht automatisch, dass Schadsoftware vorliegt. Sie sollte dennoch ernst genommen werden. Wer die Datei zusätzlich prüfen möchte, kann dafür beispielsweise VirusTotal verwenden.

**Wer Bedenken hat, eine unbekannte EXE-Datei auszuführen, sollte sie im Zweifel nicht starten.** Alternativ kann SMD aus dem Quellcode über PowerShell selbst erstellt und installiert werden. Auch ein eigener Build sollte nur aus vertrauenswürdigen Quellen erfolgen.

### Ports und Firewall

- Bei einer üblichen Standardkonfiguration beginnt SMD die Suche nach dem internen Backend-Port bei **TCP 8097**. Ist dieser belegt, wird der nächste freie Port verwendet. Bei Updates bleibt das gespeicherte Portpaar erhalten.
- Der Gateway-Client-Port übernimmt bei einer Neuinstallation den bisherigen lokalen Emby-HTTP-Port (bei Standardinstallationen häufig TCP 8096).
- Der Gateway-Client-Port ermöglicht anderen Emby-Geräten den Zugriff auf SMD und die erweiterte globale Suche.
- Der interne Backend-Port ist ausschließlich für die Kommunikation zwischen Gateway und Emby auf demselben PC bestimmt. Direkte eingehende Verbindungen werden durch die Windows-Firewall blockiert.
- Der Backend-Port darf niemals im Heimnetz freigegeben oder im Router weitergeleitet werden.
- Die Windows-Firewall-Freigabe allein richtet keine Router-Portweiterleitung ein. Ob ein Zugriff von außerhalb möglich ist, hängt von bereits vorhandenen Router-, VPN- oder Netzwerkeinstellungen ab. SMD verändert keine Routereinstellungen.
- Die Windows-Firewallregeln gelten für TCP und werden für IPv4 und IPv6 angelegt.
- Für die automatische Einrichtung der Firewallregeln benötigt das Setup einmalig Administratorrechte. Ohne diese Freigabe kann die Firewall später manuell eingerichtet werden. Bis dahin kann insbesondere die globale Suche auf anderen Emby-Geräten eingeschränkt sein.
- Das Setup erstellt Sicherungen vor Änderungen und versucht bei Fehlern, den vorherigen Zustand wiederherzustellen.
- Das Setup schreibt Protokolle in `%LOCALAPPDATA%\SmartMediaDiscovery\Setup\logs`.

Weitere Erläuterungen sind in der Setup-Schaltfläche **Info & Hinweise** verfügbar.

## 9. Lizenzen und Nutzungsbedingungen

Die SMD-eigenen Dateien werden unter `LICENSE.md` bereitgestellt: private und andere nicht-kommerzielle Nutzung, Anpassung und kostenlose Weitergabe sind erlaubt; Verkauf, kostenpflichtige Lizenzen und kommerzielle Verwertung sind nicht gestattet. Dies ist eine quelloffene Bereitstellung mit nicht-kommerziellen Bedingungen, keine OSI-anerkannte Open-Source-Lizenz.

Drittanbieter-Komponenten besitzen eigene Lizenzbedingungen. Bitte `THIRD-PARTY-NOTICES.md` und die Originaldateien im Ordner `ThirdPartyNotices` beachten.

## 10. Entwicklerhinweise

Der normale Anwender benötigt weder PowerShell noch ein .NET SDK. Wer SMD selbst aus dem Quellcode erstellen möchte, benötigt Windows x64, PowerShell 5.1 oder neuer und .NET SDK 10 oder neuer. Die Befehle werden im Hauptverzeichnis des entpackten SMD-Projekts ausgeführt.

### A) SMD neu bauen und direkt installieren

Emby muss vorher vollständig beendet sein. Der folgende Befehl stellt die benötigten Pakete wieder her, erstellt Plugin und Gateway neu und installiert sie anschließend in der vorhandenen Emby-Installation:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Build-And-Install.ps1
```

Das Skript richtet auch die benötigten Windows-Firewallregeln ein. Dafür kann Windows einmalig nach Administratorrechten fragen. Wenn die erforderlichen Regeln nicht eingerichtet und geprüft werden können, bricht das Skript die Installation ab.

### B) Installationspaket `SMD-Package.zip` neu erstellen

Dieser Befehl baut Plugin und Gateway und erstellt anschließend das fertige Installationspaket. Es wird nichts in Emby installiert:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Build-ReleasePackage.ps1
```

Die Ausgabe liegt unter `Release\SMD-Package.zip`. Das Setup findet die Datei dort automatisch.

### C) Setup-Anwendung `SMD-Setup.exe` neu erstellen

Wenn auch das eigenständige Windows-Installationsprogramm neu erstellt werden soll, wird zusätzlich folgender Befehl ausgeführt:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Build-Setup.ps1
```

Die fertige `SMD-Setup.exe` wird direkt im Hauptverzeichnis des Projekts abgelegt. Das Skript erstellt nicht das Installationspaket; dafür ist Schritt B zuständig.

### Weitere Prüfskripte

- `Test-SMDSetup.ps1`: statische Setup-Quellcodeprüfung
- `Verify-Package.ps1`: Prüfung der Projekt- und Paketvollständigkeit

Für eine normale Installation ist kein eigener Build erforderlich. Hierfür genügt die mitgelieferte `SMD-Setup.exe`.
