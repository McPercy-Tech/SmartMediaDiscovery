# SMD – Anleitung 3: Serien

## 1. Zweck und Aufbau

Der Bereich **Serien** dient dazu, Serien zu entdecken, den eigenen Bestand zu erkennen und komplette Serien aus Emby heraus an Sonarr zu übergeben. SMD ergänzt Sonarr; die eigentliche Serienverwaltung und der Download bleiben bei Sonarr.

Der Serienbereich enthält:

- **Sonarr-Suche** – direkte Suche über Sonarr, wenn die Sonarr-Verbindung aktiviert ist.
- **MDB-Listen** – Zwischenkachel zu den konfigurierten MDBList-Serienlisten. Diese Kachel ist auch sichtbar, wenn noch keine Listen eingetragen sind.

Es gibt keine zusätzlichen globalen IMDb-/Wikidata-/Trakt-Serienlisten.

## 2. Serien öffnen

Emby → **Smart Media Discovery** → **Serien**.

Unter **MDB-Listen** werden die eingetragenen Serienlisten aufgerufen. Die Einstiegskachel verwendet dasselbe feste MDB-Listen-Artwork wie im Filmbereich. Die einzelnen Serienlisten-Kacheln darunter haben kein festes SMD-Cover; Emby kann dynamisch das Cover der ersten enthaltenen Serie anzeigen. Nach dem Öffnen erscheinen die Serien als einzelne Kacheln mit ihren Covern und Bestandskennzeichen.

Nach dem Hinzufügen oder Ändern von MDBList-Serienlisten oder nach Änderungen an dynamischen Listen bei MDBList Emby **Refresh Internet Channels** ausführen.

## 3. Sonarr-Suche

Die Kachel **Sonarr-Suche** bietet eine direkte Seriensuche über Sonarr. Sie verwendet dasselbe feste, medienneutrale Artwork **SUCHE** wie Radarr- und Lidarr-Suche.

### 3.1 Suche über den Sortierungstitel starten

1. **Serien → Sonarr-Suche** öffnen.
2. Kontextmenü der Kachel aufrufen.
3. **Metadaten bearbeiten** wählen.
4. Den gewünschten Serientitel im Feld **Sortierungstitel** eintragen.
5. Metadaten speichern.

SMD erkennt die manuelle Metadatenänderung und startet die Sonarr-Suche. Der sichtbare Kachelname bleibt **Sonarr-Suche**. Zulässig sind 2 bis 100 Zeichen. Derselbe Suchbegriff wird innerhalb von drei Minuten nicht erneut gestartet.

### 3.2 Suchergebnisse und letzte Suche

Gefundene Serien erscheinen als Kacheln in **Sonarr-Suche**. Die Suche fügt noch keine Serie hinzu. Das Herz-Favorit-Symbol löst die Übergabe aus.

Die letzte Suche bleibt sichtbar, bis eine neue Suche sie ersetzt. Der Suchstand liegt im Arbeitsspeicher und geht beim Neustart des Emby-/SMD-Servers verloren.

### 3.3 Einschränkungen der Emby-Clients

Die Eingabe über Sortierungstitel setzt ein Kontextmenü und Metadatenbearbeitung voraus. Nicht jeder Emby-Client unterstützt dies. Als Alternative kann die globale Emby-Suche verwendet werden.

## 4. Globale Suche mit Sonarr

SMD erkennt die globale Emby-Suche und fragt Sonarr zusätzlich nach passenden Serien. Die normalen Emby-Suchergebnisse bleiben erhalten; die zusätzlichen Sonarr-Treffer werden in **Serien → Sonarr-Suche** bereitgestellt.

Eine globale Suche ersetzt die vorherige Sonarr-Suchliste. Es ist nicht erforderlich, denselben Begriff anschließend noch einmal über den Sortierungstitel einzugeben.

Die globale Suche fügt keine Serie automatisch hinzu. Dafür ist die ausdrückliche Herz-Favorit-Aktion erforderlich.

## 5. Eine Serie an Sonarr übergeben

### 5.1 Voraussetzungen

- Sonarr ist erreichbar.
- Sonarr-Bestandsprüfung und URL sind korrekt eingerichtet.
- Ein gültiger Sonarr-API-Key ist hinterlegt.
- **Serien über Herz-Favorit an Sonarr übergeben** ist aktiviert.
- Qualitätsprofil und Speicherordner sind ausgewählt.

### 5.2 Übergabe

1. Eine MDBList oder **Sonarr-Suche** öffnen.
2. Gewünschte Serie auswählen.
3. Herz-Favorit-Symbol betätigen.
4. SMD prüft Emby- und Sonarr-Bestand.
5. Nur wenn die Serie noch nicht vorhanden ist, wird sie an Sonarr übergeben.

SMD verwendet das eingestellte Qualitätsprofil und den Speicherordner. Sonarr wird angewiesen, die Serie zu überwachen und nach fehlenden Episoden zu suchen.

### 5.3 Wichtig: Nur ganze Serien – keine Staffel- oder Episodenauswahl

SMD übergibt ausschließlich komplette Serien. Eine Auswahl einzelner Staffeln oder Episoden ist ausdrücklich nicht vorgesehen: Es gibt nur **komplette Serie hinzufügen** oder **nicht hinzufügen**.

Wer einzelne Episoden oder bestimmte Staffeln verwalten oder herunterladen möchte, muss dafür direkt Sonarr verwenden. SMD soll Sonarr ergänzen und nicht dessen Verwaltungsfunktionen ersetzen.

## 6. Bestandskennzeichen

| Kennzeichen | Bedeutung |
|---|---|
| **E** | Serie in Emby vorhanden. |
| **S** | Serie in Sonarr vorhanden. |
| **E+S** | Serie in Emby und Sonarr vorhanden. |
| **NEU** | Weder in Emby noch Sonarr gefunden; Sonarr-Prüfung war erfolgreich. |
| **E?** | Serie in Emby vorhanden, Sonarr-Bestand aber nicht zuverlässig prüfbar. |
| **S?** | Kein bestätigter Bestand; Sonarr-Prüfung nicht zuverlässig möglich. |

**NEU** bedeutet, dass die Prüfung erfolgreich war und die Serie in keinem der beiden Bestände gefunden wurde. Ein Fragezeichen bedeutet, dass keine verlässliche Aussage über den Sonarr-Bestand möglich war.

Nach einer Übergabe kann das Cover zunächst **NEU** zeigen. Nach dem erneuten Bestandsabgleich sollte **S** erscheinen. Sobald Emby die Serie in die eigene Bibliothek aufgenommen hat, kann daraus **E+S** werden. Fehlt bei der Serie sowohl bei Sonarr als auch bei Emby ein Cover, zeigt SMD eine neutrale Ersatzgrafik mit demselben Statusbanner.

## 7. Typische Probleme

**Sonarr-Suche fehlt:** Sonarr-Verbindung und Bestandsprüfung aktivieren; URL/API-Key prüfen.

**Kontextmenü fehlt:** Anderen Emby-Client mit Metadatenbearbeitung verwenden oder globale Suche nutzen.

**Sortierungstitel startet keine Suche:** Feld Sortierungstitel ändern und speichern; 2 bis 100 Zeichen. Nicht den sichtbaren Kachelnamen ändern.

**Keine Treffer:** Sonarr-Erreichbarkeit und Suchbegriff prüfen.

**Herz fügt nicht hinzu:** Übergabeoption, API-Key, Qualitätsprofil, Speicherordner und vorhandenen Bestand prüfen.

**Einzelne Episoden gewünscht:** Direkt in Sonarr verwalten; SMD bietet keine Episoden- oder Staffelauswahl.

**Cover zeigt noch NEU:** `Refresh Internet Channels` ausführen.

## 8. Zusammenfassung

MDBList liefert Serienvorschläge. Sonarr-Suche ermöglicht die direkte Suche über Sortierungstitel; die globale Emby-Suche stellt zusätzliche Treffer ebenfalls in der Sonarr-Suchkachel bereit. Das Herz-Favorit-Symbol übergibt eine komplette Serie an Sonarr. SMD ersetzt Sonarr nicht und verwaltet keine einzelnen Staffeln oder Episoden.
