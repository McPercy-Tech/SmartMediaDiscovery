# Drittanbieter-Hinweise – Smart Media Discovery 7.0.0.5 und SMD Setup 0.4.1

Dieses Dokument nennt die Drittanbieter-Komponenten, die nach den aktuellen Projektdateien und Release-Builds in SMD enthalten sind oder deren Laufzeitbestandteile mit ausgeliefert werden. Die SMD-eigene Lizenz `LICENSE.md` gilt **nicht** für diese Komponenten.

## 1. Im SMD-Plugin bzw. SMD-Paket enthaltene Komponenten

### SkiaSharp 2.88.9 – MIT License

Verwendung: verwaltete Grafikbibliothek `SkiaSharp.dll`.

Quelle und Lizenz:
- NuGet-Paket: https://www.nuget.org/packages/SkiaSharp/2.88.9
- Projekt und Lizenztext: https://github.com/mono/SkiaSharp/blob/main/LICENSE.txt

Copyright-Hinweise aus der Projektlizenz: Xamarin, Inc. (2015–2016) und Microsoft Corporation (2017–2018).

### SkiaSharp.NativeAssets.Win32 2.88.9 – MIT License; enthaltene Skia-Bibliothek unter BSD 3-Clause

Verwendung: native Windows-x64-Datei `libSkiaSharp.dll`.

Quellen und Lizenzinformationen:
- NuGet-Paket: https://www.nuget.org/packages/SkiaSharp.NativeAssets.Win32/2.88.9
- Skia-Projekt: https://skia.org/
- Skia-Lizenz: https://github.com/google/skia/blob/main/LICENSE

Die Upstream-Skia-Bibliothek wird von Google unter der BSD 3-Clause License bereitgestellt; Copyright © 2011 Google Inc. Die BSD-Bedingungen und der Haftungsausschluss stehen weiter unten.

### YARP – Yarp.ReverseProxy 2.3.0 – MIT License

Verwendung: Reverse-Proxy-Komponente des eigenständigen SMD Gateways.

Quellen und Lizenz:
- NuGet-Paket: https://www.nuget.org/packages/Yarp.ReverseProxy/2.3.0
- Lizenztext: https://github.com/dotnet/yarp/blob/main/LICENSE.txt

Copyright © .NET Foundation and Contributors.

### System.Memory 4.6.3 – MIT License

Verwendung: NuGet-Abhängigkeit des Plugin-Projekts. Sie wird beim Build als Abhängigkeit aufgelöst; der SMD-Release-Paketbauer kopiert sie nicht als eigenständige Plugin-Datei in das SMD-Payload.

Quellen und Lizenz:
- NuGet-Paket: https://www.nuget.org/packages/System.Memory/4.6.3

Copyright liegt bei den jeweiligen .NET-Projekt-Rechteinhabern.

## 2. Nur für den Build referenzierte Emby-Komponenten

`MediaBrowser.Common` 4.8.10 und `MediaBrowser.Server.Core` 4.8.10 werden als Build-Referenzen verwendet. Der SMD-Paketbauer übernimmt diese Assemblies nicht in das veröffentlichte Plugin-Payload. Die Rechte und Lizenzbedingungen dieser Emby-Komponenten verbleiben bei Emby; diese Hinweise erteilen keine zusätzlichen Rechte daran.

## 3. Microsoft .NET 10 Runtime

Sowohl `SMD-Setup.exe` als auch das SMD Gateway werden als eigenständige Windows-x64-Anwendungen veröffentlicht. Die jeweilige Veröffentlichung enthält die für die Ausführung benötigte .NET-Runtime. Für eigenständige Veröffentlichungen ist auf dem Ziel-PC keine separate .NET-Runtime-Installation erforderlich.

Die offiziellen Microsoft-Dateien `LICENSE.txt` und `ThirdPartyNotices.txt` aus der verwendeten .NET-Installation werden durch die Release-Buildskripte in den Ordner `ThirdPartyNotices\dotnet` übernommen und zusätzlich in `SMD-Package.zip` abgelegt. Diese Originaldateien sind Bestandteil der Verteilung und müssen zusammen mit den jeweiligen Programmen aufbewahrt werden.

Weitere Informationen:
- .NET Lizenzinformationen: https://github.com/dotnet/core/blob/main/license-information.md
- .NET Bereitstellungsmodell: https://learn.microsoft.com/dotnet/core/deploying/

## 4. MIT License – Lizenztext

Die folgenden MIT-Bedingungen gelten für die oben als MIT-lizenziert ausgewiesenen Komponenten, soweit deren jeweilige Paket-/Projektlizenz nichts Abweichendes festlegt:

> MIT License
>
> Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the "Software"), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions:
>
> The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.
>
> THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.

## 5. BSD 3-Clause License – Google Skia

Copyright (c) 2011 Google Inc. All rights reserved.

Redistribution and use in source and binary forms, with or without modification, are permitted provided that the following conditions are met:

1. Redistributions of source code must retain the above copyright notice, this list of conditions and the following disclaimer.
2. Redistributions in binary form must reproduce the above copyright notice, this list of conditions and the following disclaimer in the documentation and/or other materials provided with the distribution.
3. Neither the name of the copyright holder nor the names of its contributors may be used to endorse or promote products derived from this software without specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS" AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT OWNER OR CONTRIBUTORS BE LIABLE FOR ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES (INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES; LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT (INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.

## 6. Hinweis zur Vollständigkeit

Diese Liste wurde anhand der Paketreferenzen der SMD-Projekte und der im Release-Paket tatsächlich kopierten Dateien erstellt. Bei Änderungen an Paketversionen, Build-Output oder .NET-Runtime muss diese Datei erneut mit den dann ausgelieferten Komponenten abgeglichen werden. Maßgeblich bleiben stets die mitgelieferten Original-Lizenzdateien der Drittanbieter.
