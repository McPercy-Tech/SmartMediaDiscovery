using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace SMD.Setup;

internal static class PackageValidator
{
    private const string ManifestEntryName = "manifest.json";
    private static readonly string[] RequiredFiles =
    [
        "payload/plugin/SmartMediaDiscovery.ChannelPoC.dll",
        "payload/plugin/SkiaSharp.dll",
        "payload/native/x64/libSkiaSharp.dll",
        "payload/gateway/SMD.SearchGateway.exe",
        "payload/gateway/appsettings.json"
    ];
    private static readonly string[] RequiredRootFiles =
    [
        "LICENSE.md",
        "THIRD-PARTY-NOTICES.md",
        "INSTALLATIONSANLEITUNG.md",
        "ThirdPartyNotices/dotnet/LICENSE.txt",
        "ThirdPartyNotices/dotnet/ThirdPartyNotices.txt"
    ];

    public static string? TryReadProductVersion(string packagePath)
    {
        if (string.IsNullOrWhiteSpace(packagePath) || !File.Exists(packagePath))
            return null;

        try
        {
            using var archive = ZipFile.OpenRead(packagePath);
            var manifestEntry = archive.GetEntry(ManifestEntryName);
            if (manifestEntry is null) return null;

            using var stream = manifestEntry.Open();
            var manifest = JsonSerializer.Deserialize<PackageManifest>(stream, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            });

            if (manifest is null || manifest.SchemaVersion != 1 ||
                !string.Equals(manifest.Product, "Smart Media Discovery", StringComparison.Ordinal) ||
                string.IsNullOrWhiteSpace(manifest.ProductVersion))
                return null;

            return manifest.ProductVersion.Trim();
        }
        catch
        {
            // The status panel only displays a version hint. Full validation remains
            // the responsibility of Validate(), including the SHA-256 checks.
            return null;
        }
    }

    public static PackageValidationResult Validate(string packagePath)
    {
        if (string.IsNullOrWhiteSpace(packagePath) || !File.Exists(packagePath))
        {
            return Failure(packagePath, "Die Datei SMD-Package.zip wurde nicht gefunden.");
        }

        try
        {
            using var archive = ZipFile.OpenRead(packagePath);
            var manifestEntry = archive.GetEntry(ManifestEntryName);
            if (manifestEntry is null)
            {
                return Failure(packagePath, "Das Paket enthält kein manifest.json.");
            }

            PackageManifest? manifest;
            using (var stream = manifestEntry.Open())
            {
                manifest = JsonSerializer.Deserialize<PackageManifest>(stream, new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                });
            }

            if (manifest is null || manifest.SchemaVersion != 1)
            {
                return Failure(packagePath, "Das Paketmanifest fehlt oder verwendet eine nicht unterstützte Schema-Version.");
            }

            if (!string.Equals(manifest.Product, "Smart Media Discovery", StringComparison.Ordinal))
            {
                return Failure(packagePath, "Das Paket gehört nicht zu Smart Media Discovery.");
            }

            if (!string.Equals(manifest.Architecture, "win-x64", StringComparison.OrdinalIgnoreCase))
            {
                return Failure(packagePath, $"Nicht unterstützte Paketarchitektur: {manifest.Architecture}");
            }

            if (string.IsNullOrWhiteSpace(manifest.ProductVersion) ||
                !string.Equals(manifest.PluginAssemblyVersion, manifest.ProductVersion, StringComparison.Ordinal))
            {
                return Failure(packagePath, "Produkt- und Plugin-Assemblyversion sind im Paketmanifest nicht konsistent.");
            }

            if (manifest.Files is null || manifest.Files.Count == 0)
            {
                return Failure(packagePath, "Das Paketmanifest enthält keine Dateiliste.");
            }

            var archiveEntries = new Dictionary<string, ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);
            foreach (var archiveEntry in archive.Entries)
            {
                var normalizedEntryName = NormalizeArchivePath(archiveEntry.FullName);
                if (string.IsNullOrWhiteSpace(normalizedEntryName)) continue;
                if (archiveEntries.ContainsKey(normalizedEntryName))
                    return Failure(packagePath, $"Das ZIP enthält einen doppelten Eintrag nach Pfadnormalisierung: {normalizedEntryName}");
                archiveEntries.Add(normalizedEntryName, archiveEntry);
            }

            var listed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var file in manifest.Files)
            {
                if (string.IsNullOrWhiteSpace(file.Path) || file.Path.Contains('\\') ||
                    file.Path.StartsWith('/') || file.Path.Contains(':') || file.Path.Split('/').Any(part => part is ".." or "."))
                {
                    return Failure(packagePath, $"Unsicherer oder ungültiger Paketpfad im Manifest: {file.Path}");
                }

                if (!listed.Add(file.Path))
                {
                    return Failure(packagePath, $"Der Paketpfad ist doppelt im Manifest enthalten: {file.Path}");
                }

                var normalizedManifestPath = NormalizeArchivePath(file.Path);
                if (!archiveEntries.TryGetValue(normalizedManifestPath, out var entry))
                {
                    var sameNameEntries = archive.Entries
                        .Where(x => string.Equals(Path.GetFileName(x.FullName), Path.GetFileName(normalizedManifestPath), StringComparison.OrdinalIgnoreCase))
                        .Select(x => x.FullName)
                        .Take(5)
                        .ToArray();
                    var detail = sameNameEntries.Length > 0
                        ? $" ZIP enthält gleichnamige Einträge an anderer Stelle: {string.Join(", ", sameNameEntries)}"
                        : " Im ZIP wurde auch keine gleichnamige Datei gefunden.";
                    return Failure(packagePath, $"Eine im Manifest aufgeführte Datei fehlt: {file.Path}.{detail}");
                }

                if (entry.Length != file.Length)
                {
                    return Failure(packagePath, $"Die Dateigröße stimmt nicht: {file.Path}");
                }

                using var entryStream = entry.Open();
                var hash = Convert.ToHexString(SHA256.HashData(entryStream));
                if (!string.Equals(hash, file.Sha256, StringComparison.OrdinalIgnoreCase))
                {
                    return Failure(packagePath, $"Die SHA-256-Prüfung ist fehlgeschlagen: {file.Path}");
                }
            }

            foreach (var required in RequiredFiles)
            {
                if (!listed.Contains(required))
                {
                    return Failure(packagePath, $"Eine erforderliche SMD-Datei ist nicht im Paketmanifest enthalten: {required}");
                }
            }

            foreach (var requiredRootFile in RequiredRootFiles)
            {
                if (!archiveEntries.ContainsKey(NormalizeArchivePath(requiredRootFile)))
                {
                    return Failure(packagePath, $"Eine erforderliche Lizenz- oder Dokumentationsdatei fehlt im Paket: {requiredRootFile}");
                }
            }

            return new PackageValidationResult(
                true,
                packagePath,
                manifest.ProductVersion,
                manifest.Files.Count,
                $"Paket {manifest.ProductVersion} geprüft. {manifest.Files.Count} Dateien und alle SHA-256-Prüfsummen sind gültig.",
                manifest);
        }
        catch (InvalidDataException ex)
        {
            return Failure(packagePath, $"Die ZIP-Datei ist beschädigt oder ungültig: {ex.Message}");
        }
        catch (JsonException ex)
        {
            return Failure(packagePath, $"Das Paketmanifest ist kein gültiges JSON: {ex.Message}");
        }
        catch (UnauthorizedAccessException ex)
        {
            return Failure(packagePath, $"Kein Zugriff auf das Paket: {ex.Message}");
        }
        catch (IOException ex)
        {
            return Failure(packagePath, $"Das Paket konnte nicht gelesen werden: {ex.Message}");
        }
    }

    private static string NormalizeArchivePath(string path) =>
        path.Replace('\\', '/').TrimStart('/').Replace("./", string.Empty, StringComparison.Ordinal);

    private static PackageValidationResult Failure(string? packagePath, string message) =>
        new(false, packagePath ?? string.Empty, string.Empty, 0, message);
}
