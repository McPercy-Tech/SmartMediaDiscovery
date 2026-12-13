# Smart Media Discovery

<p align="center">
  <img src="assets/smd-github-banner.svg" alt="Smart Media Discovery – Filme, Serien und Musik" width="100%">
</p>

<p align="center">
  <a href="https://github.com/McPercy-Tech/SmartMediaDiscovery/releases/tag/7.0.0.12"><img src="https://img.shields.io/badge/Release-7.0.0.12-00cfe8?style=for-the-badge" alt="Release 7.0.0.12"></a>
  <img src="https://img.shields.io/badge/Platform-Windows%20x64-0879cf?style=for-the-badge&logo=windows" alt="Windows x64">
  <img src="https://img.shields.io/badge/Emby-Server%204.10.x-52b54b?style=for-the-badge" alt="Emby Server 4.10.x">
  <img src="https://img.shields.io/badge/License-Non--Commercial-6957d5?style=for-the-badge" alt="Non-commercial license">
</p>

<p align="center">
  <strong>Mehr entdecken. Besser suchen. Gezielt verwalten.</strong><br>
  Smart Media Discovery (SMD) erweitert <a href="https://emby.media/">Emby Server</a> um eine zentrale Entdeckungs- und Suchoberfläche für Filme, Serien und Musik.
</p>

SMD verbindet Emby mit **Radarr**, **Sonarr**, **Lidarr** und **MDBList**. Du kannst Neuheiten und Empfehlungen entdecken, eigene Listen durchsuchen, Bestände vergleichen und ausgewählte Filme, Serien oder Künstler gezielt an deine Verwaltungsdienste übergeben.

> **Aktuelle Version: 7.0.0.12** · Windows 10/11 x64 · Emby Server 4.10.x

## SMD auf einen Blick

<p align="center">
  <img src="src/SmartMediaDiscovery.ChannelPoC/Assets/nav-filme.png" alt="SMD – Filme" width="18%">
  <img src="src/SmartMediaDiscovery.ChannelPoC/Assets/nav-serien.png" alt="SMD – Serien" width="18%">
  <img src="src/SmartMediaDiscovery.ChannelPoC/Assets/nav-filme-serien.png" alt="SMD – Filme und Serien" width="18%">
  <img src="src/SmartMediaDiscovery.ChannelPoC/Assets/nav-musik.png" alt="SMD – Musik" width="18%">
  <img src="src/SmartMediaDiscovery.ChannelPoC/Assets/about-smd.png" alt="SMD – Funktionen und Hilfe" width="18%">
</p>

## Funktionen

| Bereich | Was SMD bietet |
|---|---|
| **Filme** | Filmvorschläge und Neuheiten, eigene und offizielle MDBList-Filmlisten, Radarr-Suche und Bestandskennzeichen |
| **Serien** | Serien entdecken, MDBList-Serienlisten durchsuchen, Sonarr-Suche und Bestandskennzeichen |
| **Filme + Serien** | Gemeinsame MDBList-Listen mit Filmen und Serien in einer Ansicht – auch gemischte Listen |
| **Musik** | Künstler über Lidarr suchen und mit dem Lidarr-Künstlerbestand abgleichen |
| **Globale Suche** | Ergänzt die normale globale Emby-Suche um parallele Suchabfragen bei Radarr, Sonarr und Lidarr |
| **Benachrichtigungen** | Gemeinsamer Verlauf für Aufträge, die über SMD ausgelöst wurden; optionale Pop-ups auf unterstützten Emby-Clients |
| **Datenquellen** | MDBList, Wikidata, IMDb-Datenstand und optional Trakt – abhängig vom jeweiligen Bereich |

### Gezielte statt automatische Übergabe

SMD fügt keine Medien allein aufgrund einer Suche hinzu. Die Übergabe erfolgt erst nach einer bewussten Aktion über das Herz-Favorit-Symbol:

- Filme an Radarr
- Komplette Serien an Sonarr
- Komplette Künstler an Lidarr

Vorhandene Inhalte werden entsprechend dem jeweiligen Bestandsabgleich berücksichtigt. Bei Künstlern prüft SMD ausschließlich Lidarr; ein Abgleich mit der Emby-Musikbibliothek findet nicht statt.

## Systemvoraussetzungen

| Komponente | Voraussetzung |
|---|---|
| Betriebssystem | Windows 10 oder Windows 11, jeweils 64 Bit |
| Medienserver | Emby Server 4.10.x; die Installationsanleitung nennt 4.10.0 als Mindestversion |
| Zugriff | Zugriff auf das Windows-Benutzerkonto, unter dem Emby installiert ist |
| Netzwerk | Der Emby-Server muss die eingerichteten Dienste und Datenquellen erreichen können |

**Für die normale Installation nicht erforderlich:**

- kein installiertes .NET SDK
- keine separat installierte .NET-Runtime
- keine PowerShell
- keine Docker-Installation

SMD wird über das eigenständige Windows-x64-Setup installiert. Die benötigte Laufzeit ist im Setup enthalten. Es installiert das SMD-Plugin und den zugehörigen Search Gateway in der erkannten Emby-Installation.

### Optionale Integrationen

Keine dieser Integrationen muss vollständig eingerichtet werden. Du kannst SMD schrittweise konfigurieren.

| Dienst | Aufgabe |
|---|---|
| [Radarr](https://radarr.video/) | Filme suchen, Bestand prüfen und ausgewählte Filme übernehmen |
| [Sonarr](https://sonarr.tv/) | Serien suchen, Bestand prüfen und ausgewählte Serien übernehmen |
| [Lidarr](https://lidarr.audio/) | Künstler suchen, Lidarr-Bestand prüfen und ausgewählte Künstler übernehmen |
| [MDBList](https://mdblist.com/) | Eigene und offizielle Film- und Serienlisten einbinden |
| [Trakt](https://trakt.tv/) | Optionale zusätzliche Filmkategorien |
| [Emby](https://emby.media/) | Medienserver, Bibliothek, Metadaten und globale Suche |

Die URLs müssen vom Emby-Server aus erreichbar sein. API-Schlüssel werden in den SMD-Plugin-Einstellungen hinterlegt und in der Oberfläche maskiert dargestellt.

## Download

**Sicherheitshinweis:** `SMD-Setup.exe` ist als privates Hobbyprojekt bewusst nicht digital signiert. Windows SmartScreen oder Virenschutzprogramme können die Datei deshalb als unbekannt melden. Wer Bedenken hat, sollte die Datei nicht ausführen und sie vorab sorgfältig prüfen. Details und die alternative Installation aus dem Quellcode stehen in [Setup und Sicherheit](Docs/10-Setup-und-Sicherheit.md).

<p align="center">
  <a href="https://github.com/McPercy-Tech/SmartMediaDiscovery/releases/tag/7.0.0.12"><strong>➡ SMD 7.0.0.12 – Release und Download öffnen</strong></a>
</p>

Das Release enthält das vollständige SMD-Paket. Nach dem Entpacken liegt `SMD-Setup.exe` im Hauptverzeichnis. Das Installationspaket `SMD-Package.zip` befindet sich im Unterordner `Release`; das Setup sucht es dort automatisch.

## Installation

1. Das Release herunterladen und vollständig entpacken.
2. `SMD-Setup.exe` starten.
3. Im Setup die **Paketprüfung** ausführen.
4. Emby vollständig beenden. Das Setup erkennt automatisch, sobald der Emby-Prozess beendet ist.
5. **Neu installieren** auswählen und den angezeigten Schritten folgen.
6. Den Firewall-Dialog lesen und entscheiden, ob SMD die Regeln automatisch einrichten darf.
7. Nach erfolgreicher Installation Emby starten und SMD unter **Dashboard → Plugins → Smart Media Discovery** konfigurieren.

Dasselbe Setup wird für **Aktualisierung**, **Reparatur** und **Deinstallation** verwendet. Vor Änderungen erstellt es Sicherungen der betroffenen Dateien und Konfigurationen.

Die ausführliche Beschreibung steht in der [Installations- und Bedienungsanleitung](INSTALLATIONSANLEITUNG.md).

### Netzwerk, Gateway und Firewall

Emby-Clients greifen über den **Gateway-Client-Port** auf Emby und SMD zu. Der **interne Backend-Port** ist ausschließlich für die Kommunikation zwischen Gateway und Emby auf demselben PC bestimmt.

- Bei einer Neuinstallation übernimmt SMD den bisher in Emby eingestellten HTTP-Port als Gateway-Client-Port (bei Standardinstallationen häufig TCP 8096).
- Für den internen Backend-Port beginnt SMD die Suche standardmäßig bei **TCP 8097**. Ist dieser Port belegt, wird automatisch der nächste freie Port verwendet.
- Der Gateway-Client-Port muss für die gewünschten Emby-Clients erreichbar sein.
- Der interne Backend-Port bleibt lokal und wird durch die Windows-Firewall gegen direkte eingehende Verbindungen geschützt.
- **Den Backend-Port niemals im Heimnetz freigeben oder im Router beziehungsweise in der FRITZ!Box weiterleiten.**
- Eine eventuell benötigte Router-Portweiterleitung muss auf den Gateway-Client-Port zeigen. Das Setup verändert keine Routereinstellungen.

Die Firewallfreigabe ist eine lokale Regel auf dem Windows-PC und richtet allein keine Verbindung aus dem Internet ein. Für die automatische Einrichtung ist die Zustimmung zur Windows-UAC-Abfrage erforderlich. Alternativ kann die Firewall manuell eingerichtet werden. Details zu Ports, Firewall und dem Sicherheitshinweis zur nicht signierten Setup-Datei stehen in [Setup und Sicherheit](Docs/10-Setup-und-Sicherheit.md).

## Dokumentation

Die zehn ausführlichen Benutzeranleitungen liegen im Ordner [Docs](Docs/). Die Hilfeartikel sind zusätzlich innerhalb von Emby über **Über Smart Media Discovery** erreichbar.

| Anleitung | Inhalt |
|---|---|
| [01 – Einstellungen](Docs/01-Einstellungen.md) | Radarr, Sonarr, Lidarr, MDBList, API-Schlüssel und Optionen |
| [02 – Filme](Docs/02-Filme.md) | Filmrubriken, Suche, Bestandskennzeichen und Radarr |
| [03 – Serien](Docs/03-Serien.md) | Serienrubriken, Suche, Bestandskennzeichen und Sonarr |
| [04 – Globale Suche](Docs/04-Globale-Suche.md) | Emby-Suche und parallele Abfragen bei Radarr, Sonarr und Lidarr |
| [05 – Benachrichtigungen](Docs/05-Benachrichtigungen.md) | Auftragsverlauf und optionale Emby-Client-Pop-ups |
| [06 – Technische Hinweise](Docs/06-Technische-Hinweise.md) | API-Schlüssel, technische Einrichtung und Fehlerdiagnose |
| [07 – Datenquellen](Docs/07-Datenquellen.md) | Externe Datenquellen und Systemintegrationen |
| [08 – Filme + Serien](Docs/08-Filme-Serien.md) | Gemeinsame und gemischte MDBList-Listen |
| [09 – Musik](Docs/09-Musik.md) | Lidarr-Künstlersuche und Künstlerübergabe |
| [10 – Setup und Sicherheit](Docs/10-Setup-und-Sicherheit.md) | Ports, Firewall, Sicherungen und Sicherheitsverhalten |

### Weitere Projektdokumente

- [Installations- und Bedienungsanleitung](INSTALLATIONSANLEITUNG.md)
- [Änderungshistorie](CHANGELOG.md)
- [Paketmanifest und Versions-/Prüfstatus](PACKAGE-MANIFEST.md)
- [Setup-Architektur](SETUP-ARCHITEKTUR.md)
- [Lizenz und Nutzungsbedingungen](LICENSE.md)
- [Drittanbieter-Lizenzen und Hinweise](THIRD-PARTY-NOTICES.md)
- [Mitwirken und Entwickeln](CONTRIBUTING.md)

## Häufige Fragen

**Muss ich Radarr, Sonarr und Lidarr installieren?**  
Nein. Du richtest nur die Dienste ein, die du verwenden möchtest. SMD kann auch ohne eine vollständige Integration genutzt werden.

**Ersetzt SMD die normale Emby-Suche?**  
Nein. SMD ergänzt die globale Emby-Suche. Die normale Suche bleibt erhalten.

**Fügt SMD beim Suchen automatisch Filme oder Serien hinzu?**  
Nein. Eine Übergabe erfolgt nur durch eine bewusste Benutzeraktion am jeweiligen Treffer.

**Brauche ich Docker, PowerShell oder ein .NET SDK?**  
Nein, nicht für die normale Installation. Das eigenständige Setup bringt die benötigte Laufzeit mit.

**Wo finde ich Setup-Protokolle?**  
Unter `%LOCALAPPDATA%\SmartMediaDiscovery\Setup\logs` im Windows-Benutzerprofil, das das Setup ausführt.

**Bleiben meine Einstellungen bei einem Update erhalten?**  
Ja. Das Setup übernimmt die vorhandene SMD-Konfiguration einschließlich der gespeicherten API-Schlüssel und Listen. Bei der Deinstallation können die Einstellungen standardmäßig behalten oder gezielt entfernt werden.

## Fehler melden und Funktionen vorschlagen

Bitte prüfe zuerst die Dokumentation und die vorhandenen Issues. Für neue Meldungen gibt es strukturierte Vorlagen:

- [Fehler melden](https://github.com/McPercy-Tech/SmartMediaDiscovery/issues/new?template=bug_report.yml)
- [Funktionsvorschlag einreichen](https://github.com/McPercy-Tech/SmartMediaDiscovery/issues/new?template=feature_request.yml)

Vor dem Teilen von Screenshots, Logs oder Konfigurationsausschnitten müssen **API-Schlüssel, Tokens, private URLs und persönliche Pfade** entfernt werden.

Pull Requests und Entwicklungsbeiträge sind in [CONTRIBUTING.md](CONTRIBUTING.md) beschrieben. Weitere Hinweise gibt es in [Hilfe und Support](SUPPORT.md) und in der [Sicherheitsrichtlinie](SECURITY.md).

## Lizenz und Nutzungsbedingungen

Smart Media Discovery ist ein privates Hobbyprojekt. Für die SMD-eigenen Dateien gelten die Bedingungen aus [LICENSE.md](LICENSE.md):

- Private und sonstige **nicht-kommerzielle Nutzung** ist erlaubt.
- Anpassungen und Weiterentwicklung für eigene Zwecke sind erlaubt.
- Veränderte Versionen dürfen kostenlos weitergegeben werden.
- **Verkauf, kostenpflichtige Lizenzen und kommerzielle Verwertung sind nicht erlaubt.**

SMD ist **Source-Available mit nicht-kommerziellen Bedingungen**, keine OSI-anerkannte Open-Source-Lizenz. Für enthaltene Drittanbieter-Komponenten gelten deren jeweilige Lizenzbedingungen; siehe [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

## Transparenz zur Entwicklung

Smart Media Discovery wurde vollständig mithilfe künstlicher Intelligenz (KI) erstellt. Das betrifft insbesondere den Programmcode, die Benutzeroberfläche, die Dokumentation und die Build- und Setup-Bestandteile. Die Entwicklung erfolgte in enger Zusammenarbeit mit dem Projektbetreiber: Projektidee, Anforderungen, Funktionsentscheidungen, praktische Tests und die Entscheidung über die Veröffentlichung lagen beim Betreiber.

SMD ist damit ein KI-erstelltes privates Hobbyprojekt und kein kommerziell entwickeltes oder professionell betreutes Softwareprodukt. Die Nutzung erfolgt auf eigene Verantwortung; trotz Tests können Fehler, Sicherheitsprobleme oder Inkompatibilitäten auftreten.

## Entwicklung

Wer SMD selbst aus dem Quellcode bauen möchte, benötigt Windows x64 und **.NET SDK 10 oder neuer**. Die Build- und Prüfscripte befinden sich im Projektstamm:

| Skript | Zweck |
|---|---|
| `Build-And-Install.ps1` | Entwicklungs-Build mit direkter Installation |
| `Build-ReleasePackage.ps1` | Erstellt `Release/SMD-Package.zip` |
| `Build-Setup.ps1` | Erstellt die eigenständige Setup-EXE |
| `01_Test.bat` | Startet die zentrale Regressionstest- und Buildprüfung (`Test-SMD.ps1 -Build`); installiert nichts |
| `Test-SMD.ps1` | Zentrale Quelltext-, Paket- und Setup-Prüfung mit optionalen `-Build`- und `-Live`-Prüfungen |

Build-, Test- und Laufzeitstände der jeweiligen Version werden im [Paketmanifest](PACKAGE-MANIFEST.md) dokumentiert. Diese Entwicklungswerkzeuge sind für normale Anwender nicht erforderlich.
