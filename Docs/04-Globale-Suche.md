# SMD – Anleitung 4: Globale Suche

## 1. Zweck und Funktionsweise

SMD ergänzt die globale Emby-Suche um zusätzliche Abfragen bei Radarr, Sonarr und Lidarr. Die normale Emby-Suche bleibt erhalten. Die externen Suchläufe aktualisieren ihre getrennten SMD-Suchkacheln:

- Filme → **Radarr-Suche**
- Serien → **Sonarr-Suche**
- Musik → **Lidarr-Suche**

Zusätzlich kann ein Lidarr-Künstler als eigener Treffer in der globalen Emby-Ergebnisliste erscheinen. Ein Emby-Personentreffer und der separate Lidarr-Künstlertreffer bleiben zwei eigenständige Einträge. Der Lidarr-Treffer trägt L oder NEU; der Emby-Personentreffer erhält kein Lidarr-Banner. Dafür wird der Lidarr-Künstler als eigenständiger Photo-Medieneintrag im SMD-Kanal bereitgestellt, nicht als leerer MusicArtist-Ordner.

## 2. Voraussetzungen

Der SMD Search Gateway muss installiert und gestartet sein.

Für Filme müssen Radarr-Bestandsprüfung, URL und API-Key eingerichtet sein. Die Übergabeoption ist für die reine Suche nicht erforderlich.

Für Serien müssen Sonarr-Bestandsprüfung, URL und API-Key eingerichtet sein. Die Übergabeoption ist für die reine Suche ebenfalls nicht erforderlich.

Für Künstler müssen Lidarr-Bestandsprüfung, URL und API-Key eingerichtet sein. Die Herz-Übergabeoption ist für die reine Suche nicht erforderlich.

Für Künstler müssen Lidarr-Bestandsprüfung, URL und API-Key eingerichtet sein. Die Herz-Übergabeoption ist für die reine Suche nicht erforderlich.

## 3. Suche ausführen

1. Emby öffnen.
2. Auf dem Startbildschirm die globale Suche aufrufen.
3. Film-, Serien- oder Künstlernamen eingeben.
4. Suchergebnisse abwarten.

Wenn Radarr, Sonarr und/oder Lidarr aktiviert sind, werden die aktivierten Dienste parallel abgefragt. Ein Suchbegriff muss nicht vorab als Film oder Serie klassifiziert werden.

## 4. Wo erscheinen die Ergebnisse?

### 4.1 Radarr-Ergebnisse

Zusätzliche Filmtreffer erscheinen in **Smart Media Discovery → Filme → Radarr-Suche**. Die Cover zeigen die Bestandskennzeichen. Ein Film kann dort über das Herz-Favorit-Symbol an Radarr übergeben werden.

### 4.2 Sonarr-Ergebnisse

Zusätzliche Serientreffer erscheinen in **Smart Media Discovery → Serien → Sonarr-Suche**. Eine Serie kann dort über das Herz-Favorit-Symbol an Sonarr übergeben werden. SMD übergibt ausschließlich komplette Serien.

### 4.3 Lidarr-Ergebnisse

Zusätzliche Künstler-Treffer erscheinen in **Smart Media Discovery → Musik → Lidarr-Suche** und – nach abgeschlossener Kanalaktualisierung – als eigenständige Kanal-Medieneinträge in der globalen Emby-Suche. Emby zeigt einen vorhandenen Personentreffer weiterhin separat an. Künstler erhalten ausschließlich Lidarr-Kennzeichen: **L** = bereits in Lidarr vorhanden; **NEU** = noch nicht in Lidarr vorhanden. Beide Banner sind grün und verwenden die bestehende Radarr-Banneroptik. Es gibt keinen Emby-Musikbestandsabgleich und daher kein E+L. Beim Öffnen erscheint eine eigenständige Künstler-Detailansicht mit Bild und Beschreibung, jedoch ohne Album- oder Song-Unterelemente.

Die globale Suche übergibt Künstler nicht automatisch. Die Übergabe erfolgt ausschließlich gezielt über das Herz-Favorit-Symbol am Lidarr-Treffer – in der globalen Suche oder in der Lidarr-Suchkachel – und nur, wenn die Übergabeoption aktiviert ist. SMD übergibt den kompletten Künstler, keine einzelnen Alben oder Songs.

### 4.4 Doppelte Treffer

Wenn ein Film oder eine Serie bereits in Emby liegt und zugleich von Radarr beziehungsweise Sonarr gefunden wird, können zwei Treffer sichtbar sein: der normale Emby-Treffer und der zusätzliche SMD-Suchtreffer. Das ist kein doppelter Medienbestand, sondern die Darstellung zweier Quellen.

### 4.5 Coverkennzeichen als Orientierung

**Filme:** E = Emby, R = Radarr, E+R = beide, NEU = in keinem Bestand und Radarr-Prüfung erfolgreich, E?/R? = Radarr-Bestand nicht zuverlässig prüfbar.

**Serien:** E = Emby, S = Sonarr, E+S = beide, NEU = in keinem Bestand und Sonarr-Prüfung erfolgreich, E?/S? = Sonarr-Bestand nicht zuverlässig prüfbar.

**Künstler:** Emby-Treffer bleiben normale Emby-Ergebnisse ohne Lidarr-Banner. Der zusätzliche Lidarr-Treffer zeigt ausschließlich **L** (bereits in Lidarr vorhanden) oder **NEU** (noch nicht in Lidarr vorhanden). Der Lidarr-Abgleich fragt Emby nicht ab; es gibt kein E+L. Deshalb kann dieselbe globale Suche einen unmarkierten Emby-Treffer und daneben den Lidarr-Treffer mit L oder NEU anzeigen.

**NEU** ist eine bestätigte Aussage nach erfolgreicher Prüfung. Ein Fragezeichen bedeutet, dass der externe Bestand nicht zuverlässig abgefragt werden konnte.

## 5. Letzte Suchergebnisse

SMD hält jeweils den letzten Suchstand für Radarr, Sonarr und Lidarr im Arbeitsspeicher. Eine neue Suche für den jeweiligen Dienst ersetzt die vorherige Ergebnisliste. Es spielt keine Rolle, ob sie aus der globalen Suche oder über das Feld Sortierungstitel der jeweiligen Suchkachel gestartet wurde.

Die Suchstände werden nicht dauerhaft gespeichert. Nach einem Neustart des Emby-/SMD-Servers sind die vorherigen Suchergebnisse nicht mehr verfügbar.

## 6. Verarbeitung der Suchanfragen

### 6.1 Verzögerung (Debounce)

SMD wartet standardmäßig 500 Millisekunden nach der letzten erkannten Eingabe, bevor die externe Suche gestartet wird. Zwischen-Suchanfragen während des Tippens werden verworfen und nicht alle einzeln an Radarr/Sonarr/Lidarr weitergegeben.

### 6.2 Suchbegriff

Für die externe Suche gelten mindestens 2 und höchstens 100 Zeichen. Außerhalb dieses Bereichs wird keine zusätzliche SMD-Suche ausgelöst; die normale Emby-Suche bleibt unberührt.

### 6.3 Parallele Abfrage

Radarr, Sonarr und Lidarr werden unabhängig voneinander parallel abgefragt, wenn die jeweiligen Verbindungen aktiviert sind. Radarr-Ergebnisse werden in der Radarr-Suchkachel, Sonarr-Ergebnisse in der Sonarr-Suchkachel und Lidarr-Ergebnisse in der Lidarr-Suchkachel gespeichert.

### 6.4 Wartezeit

Der Gateway wartet standardmäßig höchstens 15 Sekunden auf die SMD-Gesamtsuche. Diese Obergrenze bleibt bewusst bestehen, damit TV-Clients wie der Fire TV Stick nicht durch eine lange vorgeschaltete Wartezeit in ihren Such-Timeout laufen. Danach wird die native Emby-Suche freigegeben; der SMD-Suchlauf läuft unabhängig im Hintergrund weiter. Jeder Dienst aktualisiert seinen Kanalzweig unmittelbar nach seinem eigenen Abschluss. Ist ein Zweig bereits aktualisiert, kann Emby dessen Kanalinhalte in der nativen Suche berücksichtigen. Wird ein Zweig erst nach der Freigabe fertig, stehen seine Treffer für die nächste Suchabfrage bzw. Aktualisierung der Suchansicht bereit. Es wird nicht auf den langsamsten Dienst gewartet. Die 15 Sekunden begrenzen nur das vorgeschaltete Warten und nicht die Laufzeit der nativen Emby-Suche oder der SMD-Hintergrundaufgabe.

Die Lidarr-Künstlersuche begrenzt die Ergebnisliste auf maximal 50 Künstler. Für Radarr und Sonarr gelten weiterhin unverändert die bisherigen Ergebnis- und Begrenzungsregeln.

## 7. Globale Suche und Bibliothekssuche

SMD verarbeitet nur die globale Emby-Suche. Eine Suche innerhalb einer bestimmten Bibliothek, eines Ordners oder eines Bereichs wird unverändert von Emby ausgeführt und löst keine zusätzliche Radarr-/Sonarr-/Lidarr-Suche aus.

## 8. Treffer hinzufügen

Die globale Suche fügt keine Medien automatisch hinzu.

Für Filme: **Filme → Radarr-Suche** öffnen, Film wählen und Herz-Favorit-Symbol betätigen.

Für Serien: **Serien → Sonarr-Suche** öffnen, Serie wählen und Herz-Favorit-Symbol betätigen.

Für Künstler: Den separaten Lidarr-Künstlertreffer in der globalen Suche oder den Künstler unter **Musik → Lidarr-Suche** öffnen und das Herz-Favorit-Symbol betätigen. Die globale Suche selbst startet keine Übergabe.

SMD prüft vor der Übergabe den vorhandenen Bestand. Die Übergabeoption muss in den Einstellungen aktiviert sein.

## 9. Fehlerdiagnose

**Nur Emby-Ergebnisse:** Gateway-Start, Aktivierung und Erreichbarkeit der jeweils benötigten Dienste Radarr, Sonarr und/oder Lidarr sowie deren URLs und API-Keys prüfen. Ohne Benutzertoken kann der Gateway die zusätzliche Suche nicht starten; die Emby-Suche läuft dennoch unverändert.

**Keine zusätzlichen Treffer:** Suchbegriff sowie Verbindung, Aktivierung und API-Key des jeweiligen Dienstes prüfen. Für Künstler zusätzlich Lidarr-Dienststatus und Erreichbarkeit prüfen.

**Ergebnisse erscheinen verzögert:** Die 500-ms-Eingabeverzögerung und die externe Abfrage abwarten. Der Gateway wartet standardmäßig bis zu 15 Sekunden. Bei längeren SMD-Läufen wird Emby freigegeben; SMD arbeitet im Hintergrund weiter.

**Suchkachel zeigt andere Ergebnisse:** Eine neue Suche hat den bisherigen Suchstand ersetzt.

**Andere Emby-Clients verhalten sich anders:** Der Gateway ist auf die von Emby verwendeten globalen Suchaufrufe und die Übermittlung der Benutzerauthentifizierung angewiesen. Bei Problemen die Gateway-Diagnose in Anleitung 6 verwenden.

## 10. Zusammenfassung

Die normale Emby-Suche bleibt bestehen. SMD fragt Radarr, Sonarr und Lidarr parallel ab und aktualisiert jeden Suchkanal nach Abschluss seines eigenen Suchlaufs. Schnellere Ergebnisse werden nicht durch langsamere Dienste aufgehalten. Lidarr-Künstler können zusätzlich als eigene Kanal-Treffer in der globalen Emby-Suche erscheinen; bei einem nach Ablauf der 15-Sekunden-Grenze fertiggestellten Suchlauf stehen sie spätestens für die nächste Suchabfrage bzw. Aktualisierung der Suchansicht bereit. Für Künstler gibt es ausschließlich den Lidarr-Bestandsabgleich: grün **L** oder **NEU**; Emby-Musik wird nicht abgeglichen und es gibt kein E+L. Die Künstler-Detailansicht zeigt Bild und Beschreibung, aber keine Alben oder Songs. Die Übergabe erfolgt ausschließlich über das Herz-Favorit-Symbol.
