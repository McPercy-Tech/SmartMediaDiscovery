# SMD 6.0.4 – Bildpipeline und Diagnose

## Änderungen

1. Die Root-Kachel „Über Smart Media Discovery“ hat jetzt `SmdArtwork=about-smd` und eine passende eingebettete Grafik.
2. Für Lidarr-/Benachrichtigungs-Photo-Elemente wird bei fehlendem Primary-Bild explizit `SmdFallbackArtwork=2` gesetzt und `smd-fallback-photo.png` (1:1) verwendet; `MediaType=Photo` dient zusätzlich als Erkennung. Sonstige SMD-Elemente verwenden die bestehende Hochkantgrafik.
3. `MDBListFolderImageProvider` protokolliert `Supports` und `GetImage` einmalig je Element. Sichtbar werden BaseItem-Typ, MediaType, Artwork-/Fallback-Marker, Primary-Bildstatus und Ressource.
4. `MovieStatusImageEnhancer` protokolliert dieselben relevanten Suchkachel-Durchläufe. Zeichencode, Bannertexte, Farben, Typografie und Geometrie wurden nicht geändert.
5. Die Startdiagnose erwartet neun statt sieben Hilfe-Grafiken.

## Erwartete Logzeilen

- `SMD-CHANNEL-ARTWORK: Supports`
- `SMD-CHANNEL-ARTWORK: GetImage liefert PNG`
- `SMD-IMAGE-ENHANCER: Supports für Suchkachel`
- `SMD-IMAGE-ENHANCER: EnhanceImageAsync für Suchkachel aufgerufen`
- `SMD-IMAGE-ENHANCER: Suchkachel-Banner erfolgreich gerendert`

Wenn die erste bzw. zweite Zeile für eine SMD-Suchkachel ausbleibt, wird Emby den dynamischen Provider für dieses Channel-Element nicht anfordern oder die SMD-Marker nicht in ein BaseItem übernehmen. Dann ist das keine weitere reine Grafikfrage; der nächste Schritt müsste die konkrete Emby-API-/Kanalmaterialisierung untersuchen.

## Schutz echter Cover

`Supports` und `GetImage` prüfen weiterhin `BaseItem.HasImage(ImageType.Primary, 0)`. Der Fallback wird nicht geliefert, wenn ein echtes Primary-Bild vorhanden ist. Die vorhandene Poster-/Bannerverarbeitung bleibt unverändert.

## Build

`Set-ExecutionPolicy -Scope Process Bypass -Force; .\Build-And-Install.ps1`

Kein .NET-Build oder Emby-Laufzeittest wurde in der Erstellungsumgebung ausgeführt.
