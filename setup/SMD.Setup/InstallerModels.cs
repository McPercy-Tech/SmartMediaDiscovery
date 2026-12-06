using System.Text.Json.Serialization;

namespace SMD.Setup;

internal enum SetupAction
{
    Install,
    Update,
    Repair,
    Uninstall
}

internal enum FirewallChoice
{
    Automatic,
    Manual,
    Cancel
}

internal sealed record FirewallPortPreview(int ClientPort, int? BackendPort);

internal sealed record SmdConfigurationInfo(string DirectoryPath, IReadOnlyList<string> Files);

internal sealed record EmbyEnvironmentStatus(
    bool Is64BitOperatingSystem,
    bool EmbyRunning,
    string ProgramDataDirectory,
    string SystemXmlPath,
    bool SystemXmlFound,
    int? ConfiguredHttpPort,
    int? ConfiguredHttpsPort,
    int? GatewayClientPort,
    int? GatewayBackendPort,
    bool PluginInstalled,
    bool GatewayInstalled,
    bool PortMigrationFound,
    bool GatewayPortSettingsFound,
    bool IsSmdInstalled,
    string Summary);

internal sealed class PortMigrationState
{
    public int SchemaVersion { get; set; } = 2;
    public string ProductVersion { get; set; } = string.Empty;
    public string CreatedUtc { get; set; } = string.Empty;
    public string SystemXmlPath { get; set; } = string.Empty;
    public string BackupPath { get; set; } = string.Empty;
    public int PreviousHttpServerPortNumber { get; set; }
    public int GatewayClientPort { get; set; }
    public int TargetHttpServerPortNumber { get; set; }
    public bool PreviousIsBehindProxyPresent { get; set; }
    public string? PreviousIsBehindProxy { get; set; }
    public bool PreviousProxyHeaderModePresent { get; set; }
    public string? PreviousProxyHeaderMode { get; set; }
    public bool PreviousEnableUPnPPresent { get; set; }
    public string? PreviousEnableUPnP { get; set; }
    public string AppliedIsBehindProxy { get; set; } = "true";
    public string AppliedProxyHeaderMode { get; set; } = "LanAddressesOnly";
}

internal sealed class GatewayPortSettings
{
    public int SchemaVersion { get; set; } = 1;
    public string ProductVersion { get; set; } = string.Empty;
    public int ClientPort { get; set; }
    public int BackendPort { get; set; }
    public string UpdatedUtc { get; set; } = string.Empty;
}

internal sealed record DeploymentResult(
    SetupAction Action,
    string ProductVersion,
    int ClientPort,
    int BackendPort,
    string Message);

internal sealed record InstallPaths(
    string ProgramData,
    string PluginDirectory,
    string PluginDll,
    string ManagedSkia,
    string NativeDirectory,
    string NativeSkia,
    string SmdDirectory,
    string GatewayDirectory,
    string GatewayExecutable,
    string PortMigrationState,
    string GatewayPortSettings,
    string SystemXml);
