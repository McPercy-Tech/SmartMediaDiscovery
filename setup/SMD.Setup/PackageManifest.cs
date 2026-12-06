namespace SMD.Setup;

internal sealed class PackageManifest
{
    public int SchemaVersion { get; set; }
    public string Product { get; set; } = string.Empty;
    public string ProductVersion { get; set; } = string.Empty;
    public string PluginAssemblyVersion { get; set; } = string.Empty;
    public string Architecture { get; set; } = string.Empty;
    public string MinimumEmbyVersion { get; set; } = string.Empty;
    public List<PackageFile> Files { get; set; } = [];
}

internal sealed class PackageFile
{
    public string Path { get; set; } = string.Empty;
    public long Length { get; set; }
    public string Sha256 { get; set; } = string.Empty;
}

internal sealed record PackageValidationResult(
    bool Success,
    string PackagePath,
    string ProductVersion,
    int VerifiedFileCount,
    string Message,
    PackageManifest? Manifest = null);
