# Smart Media Discovery (SMD)

**Smart Media Discovery erweitert Emby um eine zentrale Entdeckungs- und Suchoberfläche für Filme, Serien und Musik.** SMD verbindet deine Emby-Bibliothek mit Radarr, Sonarr, Lidarr und MDBList. So kannst du neue Inhalte entdecken, Listen durchstöbern, Bestände vergleichen und ausgewählte Titel gezielt an deine Verwaltungsdienste übergeben.

<sub>Aktuelle Version: **7.0.0.5** · Windows x64 · Emby Server 4.10.x</sub>

## Was bietet SMD?

- **Filme:** Entdecken von Filmvorschlägen und Neuheiten, eigene sowie offizielle MDBList-Filmlisten und Suche über Radarr.
- **Serien:** Serien entdecken, MDBList-Serienlisten durchsuchen und Suchtreffer über Sonarr finden.
- **Filme + Serien:** Gemeinsame MDBList-Listen mit Filmen und Serien in einer Ansicht.
- **Musik:** Künstler über Lidarr suchen und den Lidarr-Bestand erkennen.
- **Globale Emby-Suche:** SMD ergänzt die normale globale Suche um parallele Abfragen bei Radarr, Sonarr und Lidarr. Die normale Emby-Suche bleibt erhalten.
- **Bestandskennzeichen:** SMD zeigt – soweit der jeweilige Dienst zuverlässig abgefragt werden kann – an, ob ein Film oder eine Serie bereits in Emby beziehungsweise Radarr oder Sonarr vorhanden ist. Bei Künstlern wird ausschließlich der Lidarr-Bestand geprüft.
- **Gezielte Übergabe:** Filme, Serien und Künstler werden erst nach deiner ausdrücklichen Aktion über das Herz-Favorit-Symbol an Radarr, Sonarr oder Lidarr übergeben. Die Suche selbst fügt nichts automatisch hinzu.
- **Benachrichtigungen:** SMD verfolgt die über SMD ausgelösten Aufträge in einem gemeinsamen Verlauf. Optionale Emby-Client-Pop-ups sind zusätzlich möglich.

Nicht jede Integration muss eingerichtet werden. Trakt kann optional als zusätzliche Film-Datenquelle verwendet werden.

## Systemvoraussetzungen

| Komponente | Voraussetzung |
|---|---|
| Betriebssystem | Windows 10 oder Windows 11, jeweils 64 Bit |
| Medienserver | Emby Server 4.10.x (Installationsanleitung: mindestens 4.10.0) |
| Berechtigungen | Zugriff auf das Windows-Benutzerkonto, unter dem Emby installiert ist |
| Netzwerk | Emby-Server muss die jeweils eingerichteten Dienste und Datenquellen erreichen können |

**Für normale Anwender nicht erforderlich:**
- kein installiertes .NET SDK
- keine separat installierte .NET-Runtime
- keine PowerShell
- keine Docker-Installation

SMD wird über das eigenständige Windows-x64-Setup installiert. Das Setup bringt die benötigte Laufzeit mit und installiert das SMD-Plugin sowie den zugehörigen Search Gateway in der erkannten Emby-Installation.

### Optionale Dienste und Datenquellen

| Dienst | Zweck |
|---|---|
| [Radarr](https://radarr.video/) | Filmbestand, Filmsuche und Übernahme ausgewählter Filme |
| [Sonarr](https://sonarr.tv/) | Serienbestand, Seriensuche und Übernahme ausgewählter Serien |
| [Lidarr](https://lidarr.audio/) | Künstlerbestand, Künstlersuche und Übernahme ausgewählter Künstler |
| [MDBList](https://mdblist.com/) | Eigene und offizielle Film- und Serienlisten, auch gemischte Listen |
| [Trakt](https://trakt.tv/) | Optionale zusätzliche Filmkategorien |

Die Dienste können einzeln eingerichtet werden. Ihre URLs müssen vom Emby-Server aus erreichbar sein; die API-Schlüssel werden in den SMD-Plugin-Einstellungen hinterlegt.

## Download

**[SMD 7.0.0.5 – Release und Download öffnen](https://github.com/McPercy-Tech/SmartMediaDiscovery/releases/tag/7.0.0.5)**

Das Release enthält das vollständige SMD-Paket. Nach dem Entpacken befindet sich `SMD-Setup.exe` im Hauptverzeichnis. Das Installationspaket `SMD-Package.zip` liegt im Ordner `Release`; das Setup sucht es dort automatisch.

## Installation in Kürze

1. Release herunterladen und vollständig entpacken.
2. `SMD-Setup.exe` starten und die Paketprüfung ausführen.
3. Emby vollständig beenden. Das Setup zeigt an, sobald der Emby-Prozess beendet ist.
4. **Neu installieren** auswählen und den Anweisungen folgen.
5. Die Hinweise zur Windows-Firewall lesen und entscheiden, ob SMD die Regeln automatisch einrichten darf.
6. Nach erfolgreicher Installation Emby starten und SMD unter **Plugins → Smart Media Discovery** konfigurieren.

Für Aktualisierung, Reparatur und Deinstallation wird ebenfalls das SMD-Setup verwendet. Vor Änderungen erstellt das Setup Sicherungen der betroffenen Dateien und Konfigurationen.

### Wichtig: Gateway- und Backend-Port

Emby-Clients greifen über den **Gateway-Client-Port** auf Emby und SMD zu. Der interne **Backend-Port** ist ausschließlich für die lokale Kommunikation zwischen Gateway und Emby auf demselben PC bestimmt. Er darf weder für andere Geräte im Heimnetz noch im Router beziehungsweise in der FRITZ!Box freigegeben oder weitergeleitet werden.

Das Setup erklärt die Windows-Firewallregeln vor einer möglichen UAC-Abfrage. Die Router-Portweiterleitung wird nicht automatisch geändert. Weitere Details stehen in der [Installations- und Bedienungsanleitung](INSTALLATIONSANLEITUNG.md).

## Dokumentation

Die ausführlichen Anleitungen liegen im Ordner [Docs](Docs/). Sie sind auch innerhalb von Emby über **Über Smart Media Discovery** erreichbar.

| Anleitung | Inhalt |
|---|---|
| [01 – Einstellungen](Docs/01-Einstellungen.md) | Verbindungen, API-Schlüssel, Listen und Optionen konfigurieren |
| [02 – Filme](Docs/02-Filme.md) | Filmrubriken, Suche, Bestandskennzeichen und Radarr-Übergabe |
| [03 – Serien](Docs/03-Serien.md) | Serienrubriken, Suche, Bestandskennzeichen und Sonarr-Übergabe |
| [04 – Globale Suche](Docs/04-Globale-Suche.md) | Zusammenspiel von Emby-Suche, Radarr, Sonarr und Lidarr |
| [05 – Benachrichtigungen](Docs/05-Benachrichtigungen.md) | Auftragsverlauf und optionale Emby-Client-Pop-ups |
| [06 – Technische Hinweise](Docs/06-Technische-Hinweise.md) | Technische Einrichtung, API-Schlüssel und Fehlerdiagnose |
| [07 – Datenquellen](Docs/07-Datenquellen.md) | Verwendete Datenquellen und Systemintegrationen |
| [08 – Filme + Serien](Docs/08-Filme-Serien.md) | Gemeinsame Film- und Serienlisten |
| [09 – Musik](Docs/09-Musik.md) | Lidarr-Künstlersuche und Künstlerübergabe |
| [10 – Setup und Sicherheit](Docs/10-Setup-und-Sicherheit.md) | Ports, Firewall, Sicherungen und Sicherheitsverhalten |

Weitere Projektdokumente:
- [Installations- und Bedienungsanleitung](INSTALLATIONSANLEITUNG.md)
- [Änderungshistorie](CHANGELOG.md)
- [Paketmanifest und Versionsdetails](PACKAGE-MANIFEST.md)
- [Setup-Architektur](SETUP-ARCHITEKTUR.md)
- [Lizenz und Nutzungsbedingungen](LICENSE.md)
- [Drittanbieter-Lizenzen und Hinweise](THIRD-PARTY-NOTICES.md)

## Lizenz und Nutzung

Smart Media Discovery ist ein privates Hobbyprojekt. Für die SMD-eigenen Dateien gelten die Bedingungen aus [LICENSE.md](LICENSE.md):

- Private und sonstige **nicht-kommerzielle Nutzung** ist erlaubt.
- Anpassungen und Weiterentwicklung für eigene Zwecke sind erlaubt.
- Veränderte Versionen dürfen kostenlos weitergegeben werden.
- **Verkauf, kostenpflichtige Lizenzen und kommerzielle Verwertung sind nicht erlaubt.**

SMD ist damit **Source-Available mit nicht-kommerziellen Bedingungen**, keine OSI-anerkannte Open-Source-Lizenz. Für enthaltene Drittanbieter-Komponenten gelten deren jeweilige Lizenzbedingungen; siehe [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

## Entwickler

Wer SMD selbst aus dem Quellcode bauen möchte, benötigt Windows x64 und **.NET SDK 10 oder neuer**. Die Build- und Prüfscripte sowie die Entwicklungsabläufe sind in der Installationsanleitung und den Projektdokumenten beschrieben. Diese Entwicklungswerkzeuge sind für die normale Installation nicht erforderlich.
