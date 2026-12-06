# Datenquellen von Smart Media Discovery

SMD verwendet verschiedene externe Datenquellen und Dienste, um Film-, Serien- und Künstler-Treffer bereitzustellen und den eigenen Medienbestand in den angebundenen Diensten abzugleichen.

## 1. Externe Daten- und Listenquellen

### IMDb – Internet Movie Database

Die Filmkategorie **Bekannte Filme** basiert auf den 100 höchstplatzierten Filmen der IMDb Top 250. Verwendet wird ein gespeicherter Datenstand vom 01.11.2026.

https://www.imdb.com/chart/top/

### Wikidata

Wikidata liefert strukturierte Filmmetadaten und Veröffentlichungsdaten. Die Daten werden unter anderem für **Neue Filme**, **Demnächst** und ergänzende Filminformationen verwendet. Die strukturierten Daten von Wikidata stehen unter CC0 zur Verfügung.

https://www.wikidata.org/

https://www.wikidata.org/wiki/Wikidata:Licensing

### Trakt

Trakt ist eine optionale Datenquelle für zusätzliche Filmvorschläge: **Aktuell im Trend**, **Beliebte Filme**, **Meist erwartet** und **Kinokasse**.

https://trakt.tv/

### MDBList

MDBList ermöglicht die Einbindung eigener und offizieller Film- und Serienlisten. Die Listen werden über ihre URLs in den SMD-Einstellungen hinterlegt.

https://mdblist.com/

## 2. Systemintegrationen

### Emby

Emby stellt die eigene Film- und Serienbibliothek sowie zugehörige Metadaten bereit.

https://emby.media/

### Radarr

Radarr liefert Filmbestandsinformationen und übernimmt Filmsuche, Verwaltung und Download übergebener Filme.

https://radarr.video/

### Sonarr

Sonarr liefert Serienbestandsinformationen und übernimmt Seriensuche, Verwaltung und Download übergebener Serien.

https://sonarr.tv/

### Lidarr

Lidarr liefert den Künstlerbestand und übernimmt die Suche, Verwaltung und den Download vollständiger Künstler. SMD gleicht Künstler ausschließlich mit Lidarr ab; ein Abgleich mit der Emby-Musikbibliothek findet nicht statt.

https://lidarr.audio/

## 3. Projekttransparenz

Smart Media Discovery ist ein privates Hobby- und Bastelprojekt und kein kommerzielles Produkt.

Der Quellcode wurde vollständig mit Unterstützung der künstlichen Intelligenz **ChatGPT von OpenAI** erstellt. ChatGPT wurde für Konzeption, Programmierung, Fehleranalyse und Weiterentwicklung eingesetzt. Anforderungen, Funktionsentscheidungen und praktische Tests liegen beim privaten Projektbetreiber.

ChatGPT ist ausschließlich ein Entwicklungswerkzeug. Es ist kein Bestandteil der installierten SMD-Software und kommuniziert während des normalen Betriebs nicht mit dem Emby-Server.

https://chatgpt.com/

## 4. Hinweis zur Datenqualität

Die Vollständigkeit und Richtigkeit der angezeigten Informationen hängt von den jeweiligen Datenquellen ab. Fehlende, unvollständige oder fehlerhafte Angaben können deshalb auch bei korrekter Funktion von SMD auftreten.
