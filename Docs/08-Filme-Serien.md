# SMD – Anleitung 8: Filme + Serien

## 1. Zweck und Aufbau

Der Bereich **Filme + Serien** ist ein zusätzlicher, eigenständiger MDBList-Bereich. Er dient ausschließlich dazu, Film- und Serieninhalte aus einer gemeinsamen Listenverwaltung aufzurufen. Die Hauptkachel **Filme + Serien** hat ein festes SMD-Artwork. Die einzelnen Listen-Kacheln darunter erhalten dagegen kein festes SMD-Cover; Emby kann dynamisch das Cover des ersten enthaltenen Eintrags anzeigen. Die vorhandenen Bereiche **Filme** und **Serien** bleiben unverändert.

Unterstützt werden drei Arten von MDBList-Listen:

- reine Filmlisten,
- reine Serienlisten,
- gemischte Listen mit Filmen und Serien.

Eine Liste muss also nicht tatsächlich beide Medientypen enthalten.

## 2. Listen einrichten

1. Im Emby-Dashboard **Plugins → Smart Media Discovery → Einstellungen** öffnen.
2. Zum Feld **MDBList – Filme + Serien** wechseln.
3. Eine öffentliche MDBList-URL pro Zeile eintragen.
4. Einstellungen speichern.
5. In Emby die geplante Aufgabe **Refresh Internet Channels** ausführen.

Für alle drei MDBList-Bereiche wird derselbe gespeicherte MDBList-API-Key verwendet. Die URLs in den bisherigen Feldern **MDBList-Filmlisten** und **MDBList-Serienlisten** werden durch diese neue Einstellung nicht verändert oder übernommen.

## 3. Inhalte und Reihenfolge

SMD ruft die Liste über die gemeinsame MDBList-Ausgabe ab. Filme und Serien werden anhand des von MDBList gelieferten Medientyps unterschieden. Die Rangfolge der Einträge wird aus den Ranginformationen der MDBList-Antwort zusammengesetzt. Die einzelnen Film- und Serieneinträge behalten ihre verfügbaren Quellcover. Fehlt bei einem Eintrag ein Bild, verwendet SMD die passende neutrale Ersatzgrafik mit dem jeweiligen Statusbanner.

- Ein Film wird mit der bestehenden Filmverarbeitung dargestellt.
- Eine Serie wird mit der bestehenden Serienverarbeitung dargestellt.
- Eine reine Film- oder Serienliste verwendet denselben Ablauf; es ist keine besondere Listeneinstellung erforderlich.

## 4. Bestandskennzeichen

Die vorhandenen Bestandsprüfungen werden unverändert verwendet:

| Inhalt | Kennzeichen |
|---|---|
| Film in Emby und/oder Radarr | E, R oder E+R |
| Serie in Emby und/oder Sonarr | E, S oder E+S |

SMD führt keine zusätzliche, eigene Bestandsverwaltung für den gemeinsamen Bereich.

## 5. Herz-Favorit

Die vorhandene Herzfunktion bleibt erhalten. SMD verwendet den Medientyp des Eintrags und ruft den bereits bestehenden Übergabeweg auf:

- Film → Radarr,
- Serie → Sonarr.

Vor einer Übergabe werden wie bisher die vorhandenen Bestände geprüft. Bereits in Emby oder im jeweils zuständigen Dienst vorhandene Inhalte werden nicht erneut übergeben. Die vorhandenen Einstellungen für Radarr und Sonarr gelten unverändert.

## 6. Abgrenzung zu den übrigen Bereichen

**Filme + Serien** ergänzt die Listenfunktion, ersetzt aber keine der bestehenden Rubriken. Die Film- und Serienlisten in ihren bisherigen Bereichen, die globale Suche, die Benachrichtigungskachel und deren Abläufe bleiben eigenständig und unverändert. In **Filme + Serien** gibt es keine zusätzliche Suche und keine separate Benachrichtigungsverwaltung.

## 7. Cache und Aktualisierung

Der gemeinsame Bereich besitzt einen eigenen MDBList-Metadaten- und Seiten-Cache. Er verwendet nicht die getrennten Film- und Serienlisten-Caches. Wie die bestehenden MDBList-Bereiche beträgt die Cachezeit zwölf Stunden. Neue oder geänderte URLs werden nach **Refresh Internet Channels** als eigene Listen eingelesen. Änderungen am Inhalt einer bereits konfigurierten dynamischen Liste werden nach Ablauf des zwölfstündigen Cachefensters beim nächsten Abruf neu von MDBList gelesen; ein Kanal-Refresh erzwingt keine vorzeitige Löschung dieses Caches.

## 8. Typische Probleme

**Eine Liste erscheint nicht:** URL im Feld **MDBList – Filme + Serien** kontrollieren, API-Key prüfen und anschließend **Refresh Internet Channels** ausführen.

**Es erscheinen keine Einträge:** Prüfen, ob die MDBList-Liste öffentlich erreichbar ist und Einträge enthält. SMD übernimmt nur Einträge, die MDBList mit einem unterstützten Medientyp liefert.

**Ein Kennzeichen ist vorübergehend nicht aktuell:** Wie in den bestehenden Bereichen einen erneuten **Refresh Internet Channels** ausführen und die Erreichbarkeit von Emby, Radarr und Sonarr prüfen.
