# SMD – Anleitung 2: Filme

## 1. Zweck und Aufbau

Der Bereich **Filme** dient dazu, Filme zu entdecken, den eigenen Bestand zu erkennen und interessante Titel aus Emby heraus an Radarr zu übergeben. SMD ergänzt Radarr; die eigentliche Verwaltung und der Download bleiben bei Radarr.

Der Filmbereich enthält:

- **Radarr-Suche** – direkte Suche über Radarr.
- **MDB-Listen** – eigene und unterstützte offizielle Filmlisten, sofern konfiguriert.
- **Sonstige Listen** – die integrierten Filmvorschläge.

## 2. Filme öffnen

Emby → **Smart Media Discovery** → **Filme**.

Die Kachel **Radarr-Suche** wird bei aktivierter Radarr-Verbindung angezeigt. **MDB-Listen** erscheint, wenn mindestens eine Filmliste eingetragen ist. **Sonstige Listen** enthält die eingebauten Filmkategorien. Die Kacheln **Radarr-Suche**, **MDB-Listen** und **Sonstige Listen** verwenden festes SMD-Navigations-Artwork; Radarr-Suche nutzt dasselbe neutrale Suchmotiv wie Sonarr und Lidarr.

## 3. Filmquellen

### 3.1 MDBList

Unter **Filme → MDB-Listen** erscheint jede konfigurierte Filmliste als eigene Kachel. Die Einstiegskachel **MDB-Listen** hat ein festes SMD-Artwork, das auch im Serienbereich verwendet wird. Die einzelnen Listen-Kacheln darunter haben bewusst kein festes SMD-Cover: Emby kann stattdessen dynamisch das Cover des ersten enthaltenen Films anzeigen. Nach dem Öffnen werden die Filme als SMD-Kacheln mit ihren jeweiligen Covern und Emby-/Radarr-Bestandskennzeichen angezeigt.

Das Einstellungsfeld für die URLs heißt weiterhin **MDBList-Filmlisten**. Dieser technische Feldname ist nicht identisch mit dem sichtbaren Kachelnamen **MDB-Listen**.

Nach dem Hinzufügen oder Ändern von MDBList-URLs sowie nach einer Aktualisierung dynamischer Listen bei MDBList muss Emby **Refresh Internet Channels** ausführen.

### 3.2 Sonstige Listen

Unter **Sonstige Listen** befinden sich die integrierten Filmkategorien:

- **Bekannte Filme:** Die 100 höchstplatzierten Filme aus der IMDb Top 250, basierend auf dem Snapshot vom 01.11.2026 und ergänzt um vorhandene Wikidata-Metadaten.
- **Neue Filme:** Filme mit einem Veröffentlichungsdatum innerhalb der letzten zwölf Monate, soweit dieses in Wikidata erfasst ist.
- **Demnächst:** Filme mit einem in Wikidata hinterlegten Veröffentlichungsdatum innerhalb der kommenden 18 Monate.

Die Listen hängen von den verfügbaren Daten der Quellen ab. Wenn weder die Quelle noch Emby ein Poster liefert, verwendet SMD eine neutrale Ersatzgrafik, damit das Statusbanner trotzdem sichtbar bleibt. Sobald ein echtes Cover verfügbar ist, wird dieses bevorzugt.

### 3.3 Trakt-Listen

Wenn eine Trakt-Client-ID hinterlegt ist, erscheinen zusätzlich:

- Aktuell im Trend
- Beliebte Filme
- Meist erwartet
- Kinokasse

Ohne eingerichtete Trakt-Verbindung werden diese Kategorien nicht angezeigt.

## 4. Radarr-Suche

Die Kachel **Radarr-Suche** bietet eine direkte Filmsuche über Radarr. Ihr festes Artwork trägt nur die neutrale Bezeichnung **SUCHE** und ist identisch mit dem Suchmotiv in Serien und Musik.

### 4.1 Suche über den Sortierungstitel starten

1. **Filme → Radarr-Suche** öffnen.
2. Kontextmenü der Kachel aufrufen.
3. **Metadaten bearbeiten** wählen.
4. Den gewünschten Suchbegriff im Feld **Sortierungstitel** eintragen.
5. Metadaten speichern.

SMD erkennt eine manuelle Metadatenänderung und startet die Radarr-Suche. Der sichtbare Kachelname bleibt **Radarr-Suche**; nur der Sortierungstitel dient als Suchbegriff. Zulässig sind 2 bis 100 Zeichen. Dieselbe Suche wird innerhalb von drei Minuten nicht erneut gestartet.

### 4.2 Suchergebnisse

Die von Radarr gefundenen Filme erscheinen als Kacheln in **Radarr-Suche**. Die Suche fügt noch nichts hinzu. Erst das Herz-Favorit-Symbol löst die Übergabe aus.

### 4.3 Letzte Suche

Die Ergebnisse der letzten Suche bleiben sichtbar, bis eine neue Suche gestartet wird. Eine neue Suche ersetzt die vorherige Liste vollständig. Der Suchstand liegt im Arbeitsspeicher und geht bei einem Neustart des Emby-/SMD-Servers verloren.

### 4.4 Client-Einschränkungen

Die Eingabe über **Sortierungstitel** setzt ein Kontextmenü und die Metadatenbearbeitung für die Kachel voraus. Nicht jeder Emby-Client – insbesondere manche TV- und Streaming-Clients – bietet diese Funktion. In diesem Fall kann die globale Emby-Suche als Alternative verwendet werden.

## 5. Globale Suche mit Radarr

Die globale Emby-Suche wird vom SMD Search Gateway erkannt. SMD fragt Radarr zusätzlich nach passenden Filmen. Die regulären Emby-Suchergebnisse bleiben bestehen; die zusätzlichen Radarr-Treffer werden in **Filme → Radarr-Suche** bereitgestellt.

Auch Suchanfragen aus der globalen Suche ersetzen den bisherigen Inhalt der Radarr-Suchkachel. Es ist nicht nötig, denselben Begriff danach noch einmal über den Sortierungstitel einzugeben.

Die globale Suche fügt keinen Film automatisch hinzu. Für die Übergabe ist weiterhin das Herz-Favorit-Symbol erforderlich.

## 6. Film an Radarr übergeben

### 6.1 Voraussetzungen

- Radarr ist erreichbar.
- Radarr-Bestandsprüfung und URL sind korrekt eingerichtet.
- Ein gültiger Radarr-API-Key ist hinterlegt.
- **Filme über Herz-Favorit an Radarr übergeben** ist aktiviert.
- Qualitätsprofil und Speicherordner sind ausgewählt.

### 6.2 Übergabe

1. Eine Filmquelle oder **Radarr-Suche** öffnen.
2. Gewünschten Film auswählen.
3. Herz-Favorit-Symbol betätigen.
4. SMD prüft Emby- und Radarr-Bestand.
5. Nur wenn der Film noch nicht vorhanden ist, wird er an Radarr übergeben.

SMD verwendet das konfigurierte Qualitätsprofil und den Speicherordner und fordert Radarr zur Suche auf. Die weitere Verwaltung und der Download erfolgen in Radarr. Ein Film, der bereits in Emby oder Radarr vorhanden ist, wird nicht erneut hinzugefügt.

Kann ein Film nicht eindeutig zugeordnet werden, erfolgt keine unsichere Übergabe.

## 7. Bestandskennzeichen

| Kennzeichen | Bedeutung |
|---|---|
| **E** | Film in Emby vorhanden. |
| **R** | Film in Radarr vorhanden. |
| **E+R** | Film in Emby und Radarr vorhanden. |
| **NEU** | Weder in Emby noch Radarr gefunden; Radarr-Prüfung war erfolgreich. |
| **E?** | Film in Emby vorhanden, Radarr-Bestand aber nicht zuverlässig prüfbar. |
| **R?** | Kein bestätigter Bestand; Radarr-Prüfung nicht zuverlässig möglich. |

**NEU** ist eine positive Aussage über eine erfolgreich durchgeführte Prüfung. Ein Fragezeichen weist dagegen auf eine nicht verlässliche Bestandsabfrage hin.

Nach einer Radarr-Übergabe kann das Cover bis zum nächsten Bestandsabgleich zunächst **NEU** zeigen. Danach sollte **R** erscheinen. Nach Download und Aufnahme in die Emby-Bibliothek kann daraus **E+R** werden.

## 8. Typische Probleme

**Radarr-Suche fehlt:** Radarr-Verbindung und Bestandsprüfung in den Einstellungen aktivieren und URL/API-Key kontrollieren.

**Kontextmenü fehlt:** Anderen Emby-Client mit Metadatenbearbeitung verwenden oder globale Suche nutzen.

**Sortierungstitel startet keine Suche:** Tatsächlich das Feld Sortierungstitel ändern und speichern; mindestens 2, höchstens 100 Zeichen verwenden. Eine Änderung des sichtbaren Kachelnamens reicht nicht.

**Keine Treffer:** Radarr-Erreichbarkeit und Suchbegriff prüfen.

**Herz fügt nicht hinzu:** Übergabeoption, API-Key, Profil, Speicherordner und vorhandenen Bestand prüfen. Fehlerdetails stehen gegebenenfalls im Emby-Serverprotokoll.

**Cover zeigt noch NEU:** `Refresh Internet Channels` ausführen.

## 9. Zusammenfassung

MDBList und die integrierten Listen dienen zum Entdecken. Radarr-Suche ermöglicht eine gezielte Suche über Sortierungstitel; die globale Emby-Suche liefert ebenfalls Ergebnisse in der Radarr-Suchkachel. Das Herz-Favorit-Symbol übergibt ausdrücklich ausgewählte Filme an Radarr. SMD ergänzt Radarr und ersetzt es nicht.
