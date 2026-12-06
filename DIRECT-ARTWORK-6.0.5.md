> **Historische Notiz zu SMD 6.0.5 – nicht die aktuelle 6.0.6-Architektur.**
> In 6.0.6 wurden die damaligen `mdblist-root`- und `mdblist-list`-Ressourcen sowie deren feste Zuordnungen entfernt. Die festen Einstiegskacheln verwenden jetzt die freigegebenen `nav-*`-Artworks; einzelne MDB-Listenordner bleiben ohne starres Cover, damit Emby ihre Bilder aus dem Listeninhalt beziehen kann.

# SMD 6.0.5 – Technische Notiz: direkte Artwork-Versorgung

## Warum der bisherige Weg nicht genügte

Der Emby-Laufzeittest mit 6.0.4 zeigte, dass `MovieStatusImageEnhancer` bei Elementen mit bereits vorhandener Primary-Grafik korrekt arbeitet. `IDynamicImageProvider.Supports` und `GetImage` wurden bei den bildlosen Kanal-Suchergebnissen dagegen nicht aufgerufen. Die Kachel blieb deshalb ohne Primary-Bild; ohne Eingabedatei kann der ImageEnhancer kein Banner rendern.

## Neuer Weg

`ChannelItemInfo.ImageUrl` wird bei fehlender Quell-ImageUrl direkt auf `http://127.0.0.1:{backendPort}/emby/SMD/Artwork/{asset}?v=605` gesetzt. Emby fordert diese URL serverseitig an und speichert das Ergebnis als Primary-Bild. Die bestehende `IImageEnhancer`-Implementierung rendert anschließend das Statusbanner wie bei normalen Covern.

## Asset-Sicherheit

`SmdArtworkService` akzeptiert ausschließlich die in `SmdArtworkAssets` fest eingetragenen PNG-Dateien. Der Requestwert wird niemals als Dateisystempfad verwendet. Die Antwort wird mit `Content-Type: image/png` und einer Cache-Control-Kennung ausgeliefert. Die URL enthält `v=605`, damit Clients/Emby die vorherige Diagnosevariante nicht aus dem Cache verwenden.

## Quellenpriorität und Format

- Ein nicht-leerer Quellposter-URL-Wert wird unverändert verwendet.
- Film-/Serien-Fallback: `smd-fallback-poster.png` (Hochkant).
- Künstler-/Lidarr-Benachrichtigungs-Fallback: `smd-fallback-photo.png` (quadratisch).
- Radarr-/Sonarr-Benachrichtigungs-Fallback: Hochkant.
- About-SMD-, Hilfe- und MDBList-Navigationsgrafiken werden direkt über denselben Endpunkt geladen.

Die abschließende Windows-/Emby-Abnahme muss zusätzlich sicherstellen, dass ein später verfügbarer echter Metadatenposter einen vorher gelieferten Fallback ersetzen kann. Das darf nicht allein aus einer statischen Quelltextprüfung abgeleitet werden.
