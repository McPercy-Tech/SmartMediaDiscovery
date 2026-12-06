# SMD Setup 0.4.1 – Informationen und technische Hinweise

## Aufgaben und Paketprüfung

SMD Setup verwaltet ausschließlich Smart Media Discovery innerhalb der erkannten Emby-Installation. Emby selbst wird weder installiert noch aktualisiert. Vor jeder Bereitstellung prüft das Setup `SMD-Package.zip` neben der Setup-EXE anhand des Manifests, der Dateigrößen und der SHA-256-Prüfsummen.

## Ports und Gateway

Bei einer Neuinstallation übernimmt der SMD Gateway den bisherigen lokalen Emby-HTTP-Port als Gateway-Client-Port. Für Emby wird ein freier interner TCP-Port gesucht; Embys lokalen HTTPS-Port spart die Auswahl aus. Bei Aktualisierung und Reparatur wird das gespeicherte Portpaar übernommen.

Emby-Clients verbinden sich mit dem Gateway. Der Gateway leitet die Anfragen intern an Emby weiter. Der Backend-Port ist ausschließlich für die Kommunikation zwischen Gateway und Emby auf demselben PC bestimmt. Er wird nicht für andere Geräte im Heimnetz und nicht für das Internet geöffnet. Die Windows-Firewall blockiert direkte eingehende Verbindungen auf diesen Port. Es wird keine Router- oder FRITZ!Box-Portfreigabe für den Backend-Port eingerichtet. Der Backend-Port darf niemals im Router weitergeleitet werden.

`PublicPort` wird nicht geändert. Das Setup konfiguriert keine Router-Portweiterleitungen; eine erforderliche externe Weiterleitung muss auf den Gateway-Client-Port zeigen.

## Windows-Firewall und UAC

Vor einer möglichen Windows-UAC-Abfrage zeigt das Setup einen eigenen Erklärungsdialog. Der Anwender kann die automatische Einrichtung wählen oder ohne automatische Firewalländerung fortfahren.

Bei automatischer Einrichtung wird eine eingehende TCP-Freigabe für den Gateway-Client-Port erstellt und eine eingehende TCP-Sperre für den internen Backend-Port. Die Regeln gelten für IPv4 und IPv6. Nur diese Firewalländerung benötigt Administratorrechte.

Wenn die automatische Einrichtung abgewählt wird, läuft die SMD-Bereitstellung ohne Firewalländerung weiter. Bis zur manuellen Einrichtung können andere Emby-Clients möglicherweise nicht vollständig zugreifen; insbesondere die globale Suche kann eingeschränkt sein. Manuell ist der Gateway-Client-Port eingehend zu erlauben und der interne Backend-Port eingehend zu sperren.

Bei der Deinstallation können die SMD-Firewallregeln automatisch entfernt oder auf Wunsch des Anwenders beibehalten werden.

## Änderungen an Embys system.xml

Für die Gateway-Einbindung wird `HttpServerPortNumber` auf den internen Backend-Port gesetzt. Außerdem werden `IsBehindProxy=true`, `ProxyHeaderMode=LanAddressesOnly` und `EnableUPnP=false` gesetzt. Vorherige Werte werden gesichert und bei Deinstallation oder fehlgeschlagener Bereitstellung wiederhergestellt. `PublicPort` bleibt unverändert.

## Sicherung und Konfiguration

Vor Datei- und Konfigurationsänderungen werden betroffene Plugin-, Gateway-, Port- und Emby-Konfigurationsdateien gesichert. Nach der Bereitstellung werden alle installierten Paketdateien erneut gegen die Paketprüfsummen verglichen. Bei Fehlern versucht das Setup, den vorherigen Zustand wiederherzustellen.

Bei der Deinstallation bleiben SMD-Plugin-Konfiguration, API-Schlüssel und MDBList-Listen standardmäßig erhalten. Optional kann der Anwender die eindeutig erkannten SMD-Konfigurationsdateien löschen lassen. Der genaue Dateipfad wird im Dialog angezeigt; eine zusätzliche Löschbestätigung ist erforderlich. Das Setup löscht niemals den gesamten Emby-Konfigurationsordner. Wenn keine Datei eindeutig erkannt wird, ist die Löschoption deaktiviert. Die normale Löschung ist kein sicheres Überschreiben des Datenträgers.

Die gemeinsam genutzte `SkiaSharp.dll` im Emby-Pluginordner wird nicht entfernt. Sicherheitskopien bleiben erhalten.

## Voraussetzungen

SMD Setup 0.4.1 ist für Windows x64 und Emby Server 4.10.0 oder neuer vorgesehen. Für Installieren, Aktualisieren, Reparieren und Deinstallieren muss Emby beendet sein. Die Setup-Oberfläche überwacht den Emby-Prozess automatisch im Zwei-Sekunden-Intervall.

Die veröffentlichte Setup-EXE ist eigenständig und benötigt beim Anwender weder .NET SDK noch PowerShell. Entwickler benötigen .NET SDK 10 oder neuer.

## Copyright und Nutzungsbedingungen

SMD-eigene Dateien unterliegen `LICENSE.md`. Private und andere nicht-kommerzielle Nutzung, Anpassungen und kostenlose Weitergabe sind erlaubt. Verkauf, kostenpflichtige Lizenzen und kommerzielle Verwertung sind ausgeschlossen. Dies ist eine quelloffene Bereitstellung mit nicht-kommerziellen Bedingungen (Source-Available / Non-Commercial), keine OSI-anerkannte Open-Source-Lizenz.

Drittanbieter-Komponenten unterliegen ihren eigenen Lizenzen. Vollständige Projektübersicht und Runtime-Hinweise befinden sich in `THIRD-PARTY-NOTICES.md` und `ThirdPartyNotices`.

## Protokolle

Das Setup schreibt ein lokales Aktivitätsprotokoll unter `%LOCALAPPDATA%\SmartMediaDiscovery\Setup\logs`.


### Schutz gemeinsam genutzter Skia-Dateien bei Updates

SMD 7.0.0.5 vergleicht die vorhandenen SkiaSharp-Dateien mit dem geprüften Paket. Bereits identische Dateien werden nicht überschrieben. Abweichende Dateien werden vor jeder Installation auf Dateisperren geprüft. Ist eine Datei noch durch einen anderen Prozess geöffnet, wird abgebrochen, bevor Plugin-, Gateway- oder Portdateien geändert werden. Der Austausch und die Wiederherstellung erfolgen atomar.
