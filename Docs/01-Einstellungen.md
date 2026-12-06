# SMD – Anleitung 1: Einstellungen

## 1. Zweck dieser Anleitung

Diese Anleitung beschreibt die Konfiguration von Smart Media Discovery (SMD) innerhalb des Emby-Servers. Sie ist als Nachschlagewerk gedacht – auch dann, wenn SMD längere Zeit nicht benutzt wurde.

Die sichtbare Navigationskachel in Emby heißt **MDB-Listen**. Das vorhandene Einstellungsfeld für Film-URLs heißt aus Kompatibilitätsgründen weiterhin **MDBList-Filmlisten**; der Name des Einstellungsfelds wird durch die Umbenennung der Emby-Kachel nicht geändert.

SMD kann mit Radarr, Sonarr, Lidarr, MDBList, optional Trakt und Emby zusammenarbeiten. Nicht jede Integration muss eingerichtet werden.

## 2. SMD-Einstellungen öffnen

1. Emby-Dashboard öffnen.
2. **Plugins** aufrufen.
3. **Smart Media Discovery** auswählen.
4. Die Einstellungsseite öffnen.
5. Änderungen speichern.

Die festen Navigationskacheln verwenden ein einheitliches SMD-Artwork. Die Suchkacheln für Radarr, Sonarr und Lidarr verwenden alle dasselbe neutrale Suchmotiv. Die Kachel **MDB-Listen** hat in Filme und Serien dasselbe Artwork. Die einzelnen MDBList-Listen darunter erhalten dagegen kein festes SMD-Cover; Emby kann dort das Cover des ersten enthaltenen Eintrags verwenden.

Die eingetragenen URLs müssen vom Emby-Server aus erreichbar sein. Eine Adresse, die nur auf dem Arbeitsplatz funktioniert, muss nicht zwangsläufig auch vom Emby-Server erreichbar sein.

## 3. Trakt

**Trakt Client ID (optional – Movies)** ist optional. Sie wird für die zusätzlichen Trakt-Filmkategorien verwendet. Bleibt das Feld leer, werden diese Trakt-Kategorien nicht angeboten.

## 4. Radarr

Radarr verwaltet Filme. SMD kann den Radarr-Bestand abfragen und Filme nach ausdrücklicher Benutzeraktion an Radarr übergeben.

### 4.1 Radarr-Bestandsprüfung aktivieren

Aktiviert die Abfrage des Radarr-Bestands. Diese Prüfung ist von der eigentlichen Übergabe zu unterscheiden.

### 4.2 Radarr-URL

Adresse der Radarr-Instanz, zum Beispiel `http://127.0.0.1:7878`. Bei einem anderen Rechner muss dessen erreichbare Adresse verwendet werden.

### 4.3 Radarr-API-Key

API-Schlüssel zur Authentifizierung gegenüber Radarr. Die Schritt-für-Schritt-Ermittlung ist in Anleitung 6 **Technische Hinweise**, Abschnitt 3.1, beschrieben.

### 4.4 Filme über Herz-Favorit an Radarr übergeben

Schaltet die Übergabe über das Herz-Favorit-Symbol frei. SMD prüft vor dem Hinzufügen erneut, ob der Film bereits in Emby oder Radarr vorhanden ist. Bereits vorhandene Filme werden übersprungen.

### 4.5 Radarr-Standard-Qualitätsprofil

Qualitätsprofil, das bei einer Übergabe verwendet wird. Die verfügbaren Profile werden beim Öffnen der Einstellungen direkt aus Radarr geladen.

### 4.6 Radarr-Standard-Speicherordner

Zielordner für übergebene Filme. Die verfügbaren Root Folder werden direkt aus Radarr geladen.

### 4.7 Gespeicherten Radarr-API-Key löschen

Entfernt den gespeicherten Schlüssel. Ein vorhandener Schlüssel wird aus Sicherheitsgründen maskiert angezeigt. Ein Platzhalter bedeutet nicht, dass der Schlüssel fehlt.

## 5. Sonarr

Sonarr verwaltet Serien. Die Einrichtung ist grundsätzlich parallel zu Radarr.

### 5.1 Sonarr-Bestandsprüfung aktivieren

Aktiviert die Prüfung des Sonarr-Serienbestands. Sie ist unabhängig von der Übergabefunktion.

### 5.2 Sonarr-URL

Adresse der Sonarr-Instanz, zum Beispiel `http://127.0.0.1:8989`.

### 5.3 Sonarr-API-Key

API-Schlüssel zur Authentifizierung gegenüber Sonarr. Die Schritt-für-Schritt-Ermittlung ist in Anleitung 6 **Technische Hinweise**, Abschnitt 3.2, beschrieben.

### 5.4 Serien über Herz-Favorit an Sonarr übergeben

Schaltet die Übergabe kompletter Serien über das Herz-Favorit-Symbol frei. SMD überspringt Serien, die bereits in Emby oder Sonarr vorhanden sind. Sonarr wird angewiesen, nach fehlenden Episoden zu suchen.

### 5.5 Sonarr-Standard-Qualitätsprofil

Qualitätsprofil für neue Serien. Die verfügbaren Profile werden beim Öffnen der Einstellungen direkt aus Sonarr geladen.

### 5.6 Sonarr-Standard-Speicherordner

Root Folder für übergebene Serien. Die Liste wird aus Sonarr geladen.

### 5.7 Gespeicherten Sonarr-API-Key löschen

Entfernt den gespeicherten Sonarr-Schlüssel. Ein vorhandener Schlüssel wird maskiert dargestellt.

## 6. Lidarr – Musik

Lidarr verwaltet Künstler und deren Alben. SMD sucht Künstler und prüft ausschließlich den Lidarr-Künstlerbestand. Es gibt keinen Abgleich mit der Emby-Musikbibliothek. In SMD werden keine einzelnen Alben oder Songs als eigene Kacheln angezeigt.

### 6.1 Lidarr-Bestandsprüfung aktivieren

Aktiviert die Lidarr-Künstlersuche und den Abgleich ausschließlich mit dem Lidarr-Bestand. Die Lidarr-Unterkachel **Lidarr-Suche** erscheint unter **Musik**.

### 6.2 Lidarr-URL

Adresse der Lidarr-Instanz, standardmäßig `http://127.0.0.1:8686`. Der Emby-Server muss die Instanz erreichen können.

### 6.3 Lidarr-API-Key

API-Schlüssel für die Lidarr-Verbindung. Der Schlüssel wird maskiert gespeichert und angezeigt. Die Ermittlung ist in Anleitung 6 **Technische Hinweise**, Abschnitt 3.4, beschrieben.

### 6.4 Künstler über Herz-Favorit an Lidarr übergeben

Aktiviert die Übergabe eines ausgewählten Künstlers über das Herz-Symbol in **Musik → Lidarr-Suche** oder am separaten Lidarr-Künstlertreffer in der globalen Emby-Suche. SMD fügt den kompletten Künstler hinzu und weist Lidarr an, nach fehlenden Alben zu suchen. Die reine Suche löst keine Übergabe aus.

### 6.5 Lidarr-Standard-Qualitätsprofil

Auswahl eines verfügbaren Lidarr-Qualitätsprofils. Die Profile werden beim Öffnen der Einstellungen direkt aus Lidarr geladen. Bleibt die Auswahl leer, verwendet SMD das Standardprofil des gewählten Lidarr-Speicherpfads.

### 6.6 Lidarr-Standard-Speicherordner

Auswahl eines Root Folders aus Lidarr. Das zum Root Folder gehörende Metadatenprofil wird automatisch übernommen; dafür ist kein zusätzliches Eingabefeld erforderlich.

### 6.7 Gespeicherten Lidarr-API-Key löschen

Aktiviert die Löschoption und speichert die Einstellungen. Dadurch wird der gespeicherte Lidarr-API-Key entfernt. URL, Profil und Speicherpfad werden davon nicht automatisch gelöscht.

## 7. MDBList

MDBList stellt eigene und offizielle Film- und Serienlisten bereit. In der Emby-Navigation heißt die jeweilige Einstiegskachel in **Filme** und **Serien** einheitlich **MDB-Listen**. Die einzelnen Listen darunter behalten ihre von MDBList gelieferten Namen.

### 7.1 MDBList-API-Key (Movies und Serien)

Ein gemeinsamer API-Key wird für Film- und Serienlisten verwendet.

### 7.2 MDBList-Filmlisten

Hier wird je Zeile eine MDBList-Filmlisten-URL eingetragen. Eigene und unterstützte offizielle Listen sind möglich.

### 7.3 MDBList-Serienlisten

Hier wird je Zeile eine MDBList-Serienlisten-URL eingetragen. Unterstützte offizielle Serienlisten verwenden den Pfad `/lists/official/shows/...`.

### 7.4 MDBList – Filme + Serien

Hier wird je Zeile eine MDBList-URL für den neuen gemeinsamen Bereich **Filme + Serien** eingetragen. Unterstützt werden reine Film- und Serienlisten sowie gemischte Listen mit beiden Medientypen. Bei offiziellen Listen sind die Pfade `/lists/official/movies/...` und `/lists/official/shows/...` möglich.

Der gemeinsame Bereich verwendet denselben MDBList-API-Key wie die bisherigen Film- und Serienlisten, besitzt aber eine eigene Listenverwaltung und einen eigenen Cache. Die bestehenden Felder **MDBList-Filmlisten** und **MDBList-Serienlisten** bleiben unverändert. Weitere Informationen stehen in Anleitung 8 **Filme + Serien**.

### 7.5 Änderungen übernehmen

Nach dem Hinzufügen oder Ändern einer Listen-URL Emby die geplante Aufgabe **Refresh Internet Channels** ausführen. Änderungen am Inhalt bereits konfigurierter dynamischer MDBList-Listen werden entsprechend der zwölfstündigen Cachezeit nach dem nächsten Abruf sichtbar; ein Kanal-Refresh löscht diesen Cache nicht vorzeitig. Abschnitt 11 erklärt die Aufgabe.

### 7.6 Gespeicherten MDBList-API-Key löschen

Entfernt den gespeicherten gemeinsamen MDBList-Schlüssel.

## 8. Optionale Emby-Clientbenachrichtigungen

### 8.1 Emby-Clientbenachrichtigungen aktivieren

Schaltet zusätzliche Pop-up-Meldungen auf dem auslösenden Emby-Client frei. Die interne Benachrichtigungshistorie funktioniert unabhängig davon.

### 8.2 Emby-API-Key für Clientbenachrichtigungen

Der Schlüssel wird ausschließlich für die optionalen Client-Pop-ups benötigt. Die Erstellung ist in Anleitung 6 **Technische Hinweise**, Abschnitt 3.3, beschrieben. Ohne hinterlegten Emby-API-Key werden keine Pop-ups versendet. Der interne Benachrichtigungsverlauf bleibt trotzdem aktiv.

### 8.3 Gespeicherten Emby-API-Key löschen

Entfernt den gespeicherten Schlüssel.

Nicht jeder Emby-Client unterstützt `DisplayMessage`. Pop-ups werden nur an das auslösende Gerät versucht; sie sind kein externer Smartphone-Pushdienst.

## 9. API-Schlüssel und Zugangsdaten

Radarr, Sonarr, Lidarr, MDBList und optional Emby verwenden API-Schlüssel. Gespeicherte Schlüssel werden in der Oberfläche maskiert angezeigt. Wird der Platzhalter nicht verändert, bleibt der bisher gespeicherte Schlüssel erhalten. Soll ein Schlüssel geändert werden, muss der neue Wert eingetragen werden. Die jeweiligen Löschfunktionen entfernen ihn.

Die Schlüssel liegen in der lokalen Emby-Plugin-Konfiguration. Das Emby-Programmdatenverzeichnis und seine Sicherungen sind entsprechend zu schützen.

## 10. Typische Probleme

**Radarr oder Sonarr wird nicht erreicht:** Dienststatus, URL, Port, Erreichbarkeit vom Emby-Server und API-Key kontrollieren.

**Qualitätsprofile oder Speicherordner fehlen:** Verbindung und API-Key prüfen; die Listen werden aus Radarr, Sonarr beziehungsweise Lidarr geladen.

**Ein gespeicherter API-Key wird nicht angezeigt:** Das ist beabsichtigt; gespeicherte Schlüssel werden maskiert.

**Eine neue MDBList-Liste erscheint nicht:** Nach der Änderung `Refresh Internet Channels` ausführen.

## 11. Emby: Refresh Internet Channels

Diese geplante Emby-Aufgabe aktualisiert die von SMD bereitgestellten Inhalte. Sie ist wichtig für neue beziehungsweise geänderte MDBList-Listen und für den erneuten SMD-Bestandsabgleich, damit die Coverkennzeichen den aktuellen Stand von Emby, Radarr und Sonarr wiedergeben. Lidarr-Künstlerkennzeichen beziehen sich ausschließlich auf Lidarr.

### 11.1 Wann ausführen?

- Nach der erstmaligen Installation von SMD.
- Nach dem Hinzufügen einer MDBList-Liste.
- Nach Änderungen an dynamischen MDBList-Listen.
- Nach Bestandsänderungen in Radarr oder Sonarr, wenn die Coverkennzeichen aktualisiert werden sollen. Lidarr-Künstlerkennzeichen werden direkt anhand des Lidarr-Bestands berechnet.

### 11.2 Bestandskennzeichen und Aktualisierung

Für Filme gilt:

- **E:** Film in Emby.
- **R:** Film in Radarr.
- **E+R:** Film in Emby und Radarr.
- **NEU:** In keinem der beiden Bestände gefunden; die Prüfung war erfolgreich.
- **E? / R?:** Der Radarr-Bestand konnte nicht zuverlässig geprüft werden.

Für Künstler gilt separat: **L** = Künstler in Lidarr; **NEU** = Künstler nicht in Lidarr. Es gibt kein E+L, weil SMD die Emby-Musikbibliothek nicht abgleicht.

Für Serien gilt entsprechend:

- **E:** Serie in Emby.
- **S:** Serie in Sonarr.
- **E+S:** Serie in Emby und Sonarr.
- **NEU:** In keinem der beiden Bestände gefunden; die Prüfung war erfolgreich.
- **E? / S?:** Der Sonarr-Bestand konnte nicht zuverlässig geprüft werden.

Ein Fragezeichen bedeutet nicht, dass der Titel fehlt, sondern dass der externe Bestand nicht verlässlich geprüft werden konnte.

Beispiel: Nach der Übergabe eines Films an Radarr kann das Cover zunächst noch `NEU` zeigen. Nach dem erneuten Bestandsabgleich sollte `R` erscheinen. Sobald Emby den Film in die eigene Bibliothek aufgenommen hat, kann daraus `E+R` werden. Für Serien gilt dasselbe mit `S` und `E+S`.

### 11.3 Kanal-Refresh und Mediathek-Scan sind verschieden

`Refresh Internet Channels` aktualisiert die SMD-Kanäle und stößt den SMD-Bestandsabgleich an.

Ein normaler Emby-Mediathek-Scan lässt Emby dagegen neue Dateien auf den Festplatten erkennen. Wird ein Film von Radarr heruntergeladen, aber von Emby noch nicht in die Bibliothek aufgenommen, muss zuerst Emby den Film per Mediathek-Scan erfassen. Der SMD-Refresh ersetzt diesen Scan nicht.

### 11.4 Manuell ausführen

1. Emby-Dashboard öffnen.
2. **Geplante Aufgaben** aufrufen.
3. **Refresh Internet Channels** suchen.
4. Aufgabe manuell starten.
5. Abschluss abwarten.

### 11.5 Täglich automatisch ausführen

Empfohlen wird eine tägliche Ausführung:

1. Emby-Dashboard → **Geplante Aufgaben**.
2. **Refresh Internet Channels** auswählen.
3. Täglichen Auslöser beziehungsweise Zeitplan konfigurieren.
4. Einstellungen speichern.

Damit bleiben Listen und Bestandskennzeichen regelmäßig aktuell.

## 12. Zusammenfassung

Für die Grundfunktionen sind die jeweiligen URLs und API-Keys sowie die Bestandsprüfungen erforderlich. Die Übergabeoptionen schalten das Hinzufügen über das Herz-Favorit-Symbol frei. MDBList benötigt einen gemeinsamen API-Key für Film- und Serienlisten. Emby-Pop-ups sind optional; ohne Emby-API-Key gibt es keine Pop-ups, die interne Historie funktioniert dennoch. Nach Installation und Listenänderungen sollte `Refresh Internet Channels` ausgeführt und danach täglich geplant werden.
