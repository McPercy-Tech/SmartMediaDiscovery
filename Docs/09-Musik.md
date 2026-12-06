# SMD – Anleitung 9: Musik

## 1. Zweck

Der Musikbereich verbindet Smart Media Discovery mit Lidarr. SMD sucht Künstler, kennzeichnet den Lidarr-Bestand und übergibt ausgewählte Künstler auf ausdrückliche Aktion an Lidarr.

SMD führt keinen Abgleich mit der Emby-Musikbibliothek durch. Es gibt in SMD keine eigenen Album- oder Songkacheln. Die Verwaltung der Alben, Songs, Downloads und Importe bleibt vollständig bei Lidarr.

## 2. Musik-Kachel

Auf der SMD-Hauptseite gibt es die Kachel **Musik** mit einem eigenen Musik-Artwork. Darin befindet sich genau eine Unterkachel: **Lidarr-Suche**. Diese verwendet dasselbe neutrale Artwork **SUCHE** wie Radarr- und Sonarr-Suche. Es gibt keine zusätzlichen Musiklisten oder MDBList-Musikkategorien.

## 3. Künstler suchen

Die Suche funktioniert wie die Radarr-Suche über den Sortierungstitel:

1. **Musik → Lidarr-Suche** öffnen.
2. Metadaten dieser Kachel bearbeiten.
3. Den gesuchten Künstlernamen in das Feld **Sortierungstitel** eintragen und speichern.
4. Lidarr wird abgefragt; die Treffer erscheinen anschließend in derselben Unterkachel.

Jede neue Suche ersetzt die vorherige Ergebnisliste. Die Suchergebnisse werden im Arbeitsspeicher gehalten und nach einem Neustart neu gesucht.

Die globale Emby-Suche kann Lidarr parallel zu Radarr und Sonarr abfragen. Der Künstler erscheint sowohl in **Musik → Lidarr-Suche** als auch – nach dem Kanal-Refresh – als eigener Treffer in der globalen Emby-Ergebnisliste. Ein vorhandener Emby-Personentreffer bleibt ein separater Eintrag. Die Suche allein übergibt den Künstler nicht.

**Technischer Hinweis zur Anzeige in Emby:** Künstler-Suchergebnisse aus Lidarr werden in Emby mit dem Medientyp **„Video“** angezeigt. Es handelt sich dabei trotzdem um Künstler-Treffer. Eine separate Anzeige als Künstler ist über die verwendete Emby-Kanalschnittstelle nicht möglich.

## 4. Lidarr-Kennzeichen

Jeder Künstler-Treffer zeigt ausschließlich den Status des Lidarr-Künstlerbestands:

- **L** – der Künstler ist bereits in Lidarr vorhanden.
- **NEU** – der Künstler ist noch nicht in Lidarr vorhanden.

Beide Banner sind grün und verwenden dieselbe horizontale Bannerform, Schrift und Gestaltung wie die bestehenden Radarr-Banner. Radarr bleibt orange; Sonarr wird hellblau dargestellt. Liefert Lidarr für einen Künstler kein Cover und findet auch Emby keines, zeigt SMD eine neutrale Ersatzgrafik, auf der das grüne Statusbanner sichtbar bleibt. Emby wird für die Musik-Bestandsprüfung nicht abgefragt; daher gibt es kein kombiniertes Kennzeichen E+L.

Wenn der Lidarr-Bestand nicht zuverlässig geprüft werden kann, zeigt SMD keine möglicherweise falschen L/NEU-Banner und stattdessen einen entsprechenden Hinweis.

## 5. Künstler an Lidarr übergeben

Der Künstler wird als eigenständige Detailkarte mit Bild und Beschreibung geöffnet. Es gibt keine Album- oder Song-Unterelemente. Die Übergabe erfolgt ausschließlich über das **Herz-Favorit-Symbol** am Künstler in der Lidarr-Suche oder am separaten Lidarr-Künstlertreffer in der globalen Emby-Suche. Die globale Suche selbst führt keine Übergabe aus.

SMD übergibt den kompletten Künstler an Lidarr. Lidarr erhält das Qualitätsprofil und den ausgewählten Speicherpfad aus den SMD-Einstellungen sowie automatisch das zugehörige Metadatenprofil des Root Folders. Die Suche nach fehlenden Alben wird angestoßen.

Wenn der Künstler bereits in Lidarr vorhanden ist, wird er nicht erneut hinzugefügt. Die Übergabe muss in den Plugin-Einstellungen aktiviert sein.

## 6. Einstellungen

Unter **Plugins → Smart Media Discovery** stehen folgende Lidarr-Felder zur Verfügung:

- **Lidarr-Bestandsprüfung aktivieren:** aktiviert Künstler-Suche und Lidarr-Bestandsabgleich.
- **Lidarr-URL:** Adresse der Lidarr-Instanz (Standardport 8686).
- **Lidarr-API-Key:** Zugangsschlüssel für die Lidarr-API; gespeicherte Schlüssel werden maskiert.
- **Künstler über Herz-Favorit an Lidarr übergeben:** aktiviert die gezielte Herz-Übergabe.
- **Lidarr-Standard-Qualitätsprofil:** Auswahl aus den von Lidarr geladenen Profilen.
- **Lidarr-Standard-Speicherordner:** Auswahl aus den von Lidarr geladenen Root Folders.
- **Gespeicherten Lidarr-API-Key löschen:** entfernt den gespeicherten Schlüssel beim Speichern der Einstellungen.

Das Standard-Metadatenprofil wird automatisch aus dem ausgewählten Lidarr-Root-Folder übernommen. Es ist deshalb keine zusätzliche Menüauswahl notwendig.

## 7. Benachrichtigungen

Für über SMD an Lidarr übergebene Künstler gibt es drei gemeinsame Benachrichtigungsereignisse:

1. Künstler hinzugefügt.
2. Download läuft.
3. Download abgeschlossen.

Die Meldungen erscheinen in der zentralen SMD-Benachrichtigungskachel und werden – bei aktivierten Emby-Clientbenachrichtigungen – zusätzlich an das auslösende Emby-Gerät gesendet. Die Ereignisse hängen am Lidarr-Auftrag, nicht an der Suchquelle. Es gibt keine Album- oder Song-Einzelmeldungen.

## 8. Fehlerdiagnose

**Keine Lidarr-Suchergebnisse:** Lidarr-URL, API-Key, Dienststatus und Erreichbarkeit vom Emby-Server prüfen.

**Qualitätsprofile oder Speicherpfade fehlen:** Verbindung und API-Key prüfen und die Einstellungen erneut öffnen.

**Kein L/NEU-Banner:** SMD zeigt bewusst keinen Status, wenn der Lidarr-Bestand nicht zuverlässig abgefragt werden konnte. Emby-Neustart/Erreichbarkeit und Lidarr-Protokoll prüfen.

**Herz-Übergabe erfolgt nicht:** Prüfen, ob die Übergabeoption aktiviert ist, ob der Künstler eine gültige MusicBrainz-Artist-ID besitzt und ob Qualitätsprofil sowie Speicherpfad verfügbar sind. Die Serverprotokolle dürfen keinen JSON-Serialisierungsfehler für `LidarrArtistAdd` zeigen.

**Keine Benachrichtigung nach der Übergabe:** Prüfen, ob die Übergabe tatsächlich von SMD ausgelöst wurde. Direkt in Lidarr hinzugefügte Künstler werden nicht in die SMD-Historie aufgenommen.

## 9. Zusammenfassung

Musik enthält nur die Unterkachel **Lidarr-Suche**. Die Suche nutzt den Sortierungstitel, die Treffer zeigen ausschließlich grüne Lidarr-Kennzeichen **L** oder **NEU**, und die vollständige Künstlerübergabe erfolgt über das Herz-Favorit-Symbol. Lidarr verwaltet danach Alben, Songs und Downloads; SMD überwacht die drei vereinbarten Künstlerereignisse im gemeinsamen Benachrichtigungsverlauf.
