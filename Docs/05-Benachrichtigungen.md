# SMD – Anleitung 5: Benachrichtigungen

## 1. Zweck

SMD verfolgt Film-, Serien- und Künstleraufträge, die ausdrücklich über SMD an Radarr, Sonarr oder Lidarr übergeben wurden. Andere Aufträge, die direkt in Radarr, Sonarr oder Lidarr angelegt wurden, werden nicht in diese SMD-Historie aufgenommen.

Es gibt zwei getrennte Ausgabemöglichkeiten:

1. **Benachrichtigungsverlauf in SMD:** die letzten 20 Einträge, dauerhaft im Emby-Programmdatenverzeichnis gespeichert.
2. **Optionale Emby-Client-Pop-ups:** zusätzliche Nachrichten auf dem auslösenden Emby-Gerät. Dafür sind aktivierte Clientbenachrichtigungen und ein Emby-API-Key erforderlich.

Ohne Emby-API-Key gibt es keine Pop-ups. Der interne Verlauf funktioniert trotzdem.

## 2. Benachrichtigungen öffnen

Emby → **Smart Media Discovery** → **Benachrichtigungen**.

Die Navigationskachel **Benachrichtigungen** besitzt ein eigenes festes SMD-Artwork und zeigt nicht das Cover der zuletzt eingegangenen Meldung. Die einzelnen Benachrichtigungseinträge darunter behalten dagegen ihr jeweiliges Film-, Serien- oder Künstlercover.

Die neueste Meldung steht oben. Ein Eintrag enthält – soweit verfügbar – Cover, Titel, Statusbanner, Beschreibung, Datum/Uhrzeit und Quelle. Die Bannerfarbe richtet sich einheitlich nach der Plattform und nicht nach dem Ereignisstatus: Radarr orange, Sonarr hellblau und Lidarr grün. Fehlt ein Cover, verwendet SMD dieselbe neutrale Ersatzgrafik wie in den Suchlisten, sodass das Banner weiterhin sichtbar bleibt.

SMD speichert maximal 20 Einträge. Beim 21. Eintrag wird der älteste entfernt. Die Historie bleibt über einen Emby-Neustart hinweg erhalten.

Die Kachel aktualisiert sich bei neuen oder geänderten Statusmeldungen automatisch. `Refresh Internet Channels` ist dafür normalerweise nicht erforderlich.

## 3. Was wird überwacht?

Nur Aufträge, die SMD selbst über das Herz-Favorit-Symbol an Radarr, Sonarr oder Lidarr übergeben hat. Manuell in den Diensten angelegte Inhalte sowie deren Downloads werden nicht von SMD verfolgt.

## 4. Filmstatus – Radarr

SMD überwacht den übergebenen Film und wertet Radarr-Befehle, History, Queue und bestätigten Filmdateibestand aus.

Mögliche Meldungen und Bedeutungen:

- **An Radarr übergeben:** Radarr hat den Film aufgenommen.
- **Release gefunden:** Ein passender Release wurde gefunden.
- **Download wartet:** Der Download ist vorgemerkt oder wartet.
- **Downloads laufen:** Der Download ist aktiv.
- **Import wartet / Import läuft:** Radarr wartet auf den Import oder verarbeitet ihn.
- **Download importiert:** Radarr bestätigt den Filmdateieintrag.
- **Download fehlgeschlagen:** Radarr meldet einen Downloadfehler.
- **Neuer Downloadversuch:** Radarr versucht es erneut.
- **Kein passender Release gefunden:** Die Suche hat keinen geeigneten Release ergeben.
- **Suchstatus prüfen:** SMD konnte den Suchabschluss nicht zuverlässig nachweisen.
- **Import nicht bestätigt:** Queue ist beendet, ein erfolgreicher Import wurde aber nicht bestätigt.
- **Download pausiert / Import blockiert:** Radarr meldet einen pausierten oder blockierten Vorgang.
- **Radarr-Suche fehlgeschlagen:** Die Suchanforderung wurde mit einem Fehler beendet.

Bei leerer Queue ohne bestätigten Import wartet SMD eine Ruhephase von 60 Sekunden ab und prüft den Status erneut.

## 5. Serienstatus – Sonarr

SMD fasst die Episodenvorgänge einer über SMD hinzugefügten Serie zu einem einzigen Serienvorgang zusammen. Es gibt keine eigene Kachel und kein Pop-up je Episode.

Mögliche Meldungen:

- **An Sonarr übergeben:** Sonarr hat die komplette Serie aufgenommen.
- **Suche läuft:** Sonarr sucht nach fehlenden Episoden.
- **Downloads laufen:** Episoden werden geladen.
- **Import läuft:** Episoden werden importiert.
- **Downloads und Import laufen:** Beides findet parallel statt.
- **Downloadprüfung läuft:** Sonarr prüft einen Downloadfehler.
- **Übergabe prüfen:** Suchbefehl ist beendet, die Weitergabe an den Downloadclient wird noch geprüft.
- **Alle Episoden geladen:** Alle von SMD erfassten Ziel-Episoden sind importiert.
- **Keine fehlenden Episoden:** Die Suche war erfolgreich, es gibt aktuell keine fehlenden, bereits ausgestrahlten Episoden.
- **Keine Releases gefunden:** Fehlende Episoden konnten nicht durch passende Releases versorgt werden.
- **Teilweise geladen:** Einige Ziel-Episoden sind importiert, andere nicht.
- **Downloadfehler:** Sonarr meldet einen entsprechenden Fehler.
- **Ergebnis unvollständig:** Die Episodenliste beziehungsweise der Status konnte nicht vollständig ausgewertet werden.
- **Serie nicht mehr in Sonarr vorhanden:** Die Serie wurde in Sonarr entfernt.

Der Fortschritt wird zusammengefasst angezeigt, beispielsweise als Anzahl importierter Episoden. Zwischenstandsänderungen aktualisieren den bestehenden Verlaufseintrag still. Pop-ups werden bei Sonarr im Wesentlichen bei Übergabe und Abschluss versendet, nicht pro Episode.

## 6. Künstlerstatus – Lidarr

SMD überwacht ausschließlich Künstler, die über das Herz-Favorit-Symbol am Lidarr-Treffer – in **Musik → Lidarr-Suche** oder in der globalen Emby-Suche – an Lidarr übergeben wurden. Die Benachrichtigungen funktionieren unabhängig davon, ob die Künstler-Suche über die globale Emby-Suche oder über die Sortierungstitel-Suche in der Musik-Kachel gestartet wurde. Entscheidend ist die tatsächliche Herz-Übergabe an Lidarr; die globale Suche selbst löst keine Übergabe aus.

Es gibt genau drei Künstlerereignisse:

- **Künstler hinzugefügt:** Lidarr hat den Künstler aufgenommen.
- **Download läuft:** Lidarr meldet einen gestarteten Download beziehungsweise einen laufenden Import.
- **Download abgeschlossen:** Die von der SMD-Übergabe gestarteten Künstlerdownloads sind importiert und die Queue ist anschließend für die Ruhephase leer.

SMD übergibt immer den kompletten Künstler. Es entstehen keine einzelnen Album- oder Songbenachrichtigungen.

## 7. Optionale Emby-Clientbenachrichtigungen

### 7.1 Aktivieren

Im Emby-Dashboard → **Plugins → Smart Media Discovery** die Option **Emby-Clientbenachrichtigungen aktivieren** einschalten.

### 7.2 API-Key

Das Feld **Emby-API-Key für Clientbenachrichtigungen** ist ausschließlich für die Pop-ups erforderlich. Wer keine Pop-ups möchte, lässt es leer. Ohne Schlüssel sendet SMD keine Emby-Pop-ups; die interne Benachrichtigungshistorie bleibt aktiv. Die Erstellung des Schlüssels ist in Anleitung 6 **Technische Hinweise**, Abschnitt 3.3, beschrieben.

### 7.3 Ursprungsgerät

Bei aktuellen Übergaben versucht SMD, das Gerät zu ermitteln, von dem die Übergabe gestartet wurde, und die Pop-ups gezielt dorthin zu senden. Andere Emby-Clients werden nicht automatisch benachrichtigt. Wenn das Ursprungsgerät nicht eindeutig erkannt wird, bleibt der Verlaufseintrag bestehen, auch wenn kein Pop-up verschickt wird. Ältere, aus Vorgängerversionen übernommene Tracking-Aufträge ohne gespeicherte Ursprungsgeräte-Zuordnung können noch den früheren Versand an alle kompatiblen aktiven Emby-Sitzungen verwenden.

### 7.4 Clientunterstützung

Der Client muss die Emby-Funktion `DisplayMessage` unterstützen und als aktive Sitzung erreichbar sein. Nicht alle Emby-Clients unterstützen Pop-ups. Sie sind kein separater Smartphone-Pushdienst und erreichen kein ausgeschaltetes oder nicht verbundenes Gerät. Bei älteren übernommenen Tracking-Aufträgen kann der frühere Versand an alle kompatiblen aktiven Sitzungen bestehen bleiben; neue Übergaben verwenden die Ursprungsgeräte-Zuordnung.

## 8. Verlauf und Pop-up im Vergleich

| Eigenschaft | Verlauf | Pop-up |
|---|---|---|
| Dauerhaft gespeichert | Ja | Nein |
| Emby-API-Key nötig | Nein | Ja |
| Aktive Client-Sitzung nötig | Nein | Ja |
| Funktioniert ohne DisplayMessage-Unterstützung | Ja | Nein |
| Maximal 20 Einträge | Ja | Nicht zutreffend |

Die Pop-ups sind optional. Die Historie und Statusüberwachung sind davon unabhängig.

## 9. Aktualisierung

Radarr-, Sonarr- und Lidarr-Aufträge werden ungefähr alle 20 Sekunden abgefragt. Statusänderungen können deshalb mit kurzer Verzögerung erscheinen. SMD aktualisiert den Benachrichtigungskanal automatisch.

## 10. Typische Probleme

**Kein Eintrag nach Übergabe:** Prüfen, ob die Übergabe erfolgreich war und ob der Auftrag über SMD ausgelöst wurde.

**Leerer Verlauf:** Direkt in Radarr, Sonarr oder Lidarr hinzugefügte Aufträge werden nicht verfolgt.

**Keine Pop-ups:** API-Key leer/ungültig, Option deaktiviert, Client ohne `DisplayMessage`, keine aktive Sitzung oder Ursprungsgerät nicht erkannt. Der Verlauf sollte dennoch funktionieren.

**Serie erzeugt nicht pro Episode eine Meldung:** Beabsichtigt; Sonarr-Episoden werden zu einem Serienvorgang zusammengefasst.

## 11. Zusammenfassung

Der Verlauf speichert maximal 20 SMD-eigene Aufträge dauerhaft. Radarr meldet wichtige Schritte des Filmauftrags. Sonarr bündelt Episodenstatus zu einem Serienvorgang. Emby-Pop-ups sind ein optionales Extra: Ohne Emby-API-Key werden keine Pop-ups gesendet, die interne Historie läuft unverändert weiter.
