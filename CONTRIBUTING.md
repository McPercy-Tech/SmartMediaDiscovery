# Mitwirken an Smart Media Discovery

Danke für dein Interesse an SMD. Das Projekt ist ein privates Hobbyprojekt. Vorschläge, Fehlerberichte und freiwillige Verbesserungen sind willkommen; eine Annahme oder zeitnahe Bearbeitung kann nicht zugesagt werden.

## Vor einer Änderung

1. Prüfe, ob das Thema bereits als GitHub Issue oder in den Release-Hinweisen dokumentiert ist.
2. Beschreibe bei größeren Änderungen zuerst das gewünschte Verhalten in einem Issue.
3. Halte Änderungen möglichst klein und auf ein klar abgegrenztes Problem beschränkt.
4. Ändere keine Versions-, Cache- oder Emby-Channel-Kennungen ohne nachvollziehbaren Grund und dokumentiere notwendige Migrationen.

## Entwicklungsumgebung

- Windows 10 oder Windows 11, 64 Bit
- .NET SDK 10 oder neuer
- Eine Testinstallation von Emby Server 4.10.x
- Je nach Änderung erreichbare Testinstanzen von Radarr, Sonarr, Lidarr oder MDBList

Normale Anwender benötigen diese Entwicklungswerkzeuge nicht. Das veröffentlichte Setup ist eigenständig.

## Build und Prüfungen

Die wichtigsten Skripte im Projektstamm sind:

| Skript | Zweck |
|---|---|
| `Build-And-Install.ps1` | Entwicklungs-Build mit direkter Installation |
| `Build-ReleasePackage.ps1` | Erstellt `Release/SMD-Package.zip` |
| `Build-Setup.ps1` | Erstellt die eigenständige Setup-EXE |
| `Test-SMDSetup.ps1` | Statische Setup-Quellcodeprüfungen |
| `Verify-Package.ps1` | Prüft Paketvollständigkeit und Release-Verträge |

Führe die für deine Änderung passenden Prüfungen aus und beschreibe im Pull Request genau, was tatsächlich getestet wurde. Behaupte keine Laufzeitprüfung, wenn nur statische Tests oder ein Build ausgeführt wurden.

## Pull Requests

Ein Pull Request sollte enthalten:

- Zweck und kurze Beschreibung der Änderung
- Betroffene Bereiche (Plugin, Gateway, Setup, Dokumentation oder Artwork)
- Reproduzierbare Schritte zur Prüfung
- Ergebnis der ausgeführten Builds und Tests
- Hinweise auf mögliche Auswirkungen auf bestehende Einstellungen, API-Schlüssel, Caches oder Emby-Konfigurationen

Bitte keine großflächigen Umformatierungen zusammen mit funktionalen Änderungen einreichen.

## Sicherheit und Zugangsdaten

**Niemals echte Zugangsdaten einchecken oder in Issues, Screenshots und Logs veröffentlichen.** Dazu gehören insbesondere API-Schlüssel von Emby, Radarr, Sonarr, Lidarr und MDBList sowie private URLs, Tokens und persönliche Pfade. Vor dem Teilen von Logs müssen solche Angaben entfernt oder unkenntlich gemacht werden.

## Lizenz

Für SMD-eigene Dateien gelten die Bedingungen aus [LICENSE.md](LICENSE.md). Nicht-kommerzielle Nutzung, Anpassungen und kostenlose Weitergabe sind erlaubt. Verkauf, kostenpflichtige Lizenzen und kommerzielle Verwertung sind ausgeschlossen. Drittanbieter-Komponenten können abweichenden Lizenzbedingungen unterliegen; siehe [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
