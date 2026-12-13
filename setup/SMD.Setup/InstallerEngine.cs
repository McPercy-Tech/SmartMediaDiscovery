using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Security;
using System.Text;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;

namespace SMD.Setup;

internal sealed class InstallerEngine
{
    private const string PluginFileName = "SmartMediaDiscovery.ChannelPoC.dll";
    private const string ManagedSkiaFileName = "SkiaSharp.dll";
    private const string NativeSkiaFileName = "libSkiaSharp.dll";
    private const string GatewayExeName = "SMD.SearchGateway.exe";
    private const int MinimumPort = 1024;
    private const int MaximumPort = 65535;
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    private readonly string _packagePath;

    public InstallerEngine(string packagePath)
    {
        _packagePath = packagePath;
    }

    public EmbyEnvironmentStatus GetEnvironmentStatus()
    {
        var paths = GetPaths();
        var embyRunning = IsProcessRunning("EmbyServer");
        var httpPort = TryReadPort(paths.SystemXml, "HttpServerPortNumber");
        var httpsPort = TryReadPort(paths.SystemXml, "HttpsPortNumber");
        var migrationFound = File.Exists(paths.PortMigrationState);
        var portSettingsFound = File.Exists(paths.GatewayPortSettings);
        var gatewayClientPort = (int?)null;
        var gatewayBackendPort = (int?)null;

        if (portSettingsFound)
        {
            try
            {
                var settings = ReadJson<GatewayPortSettings>(paths.GatewayPortSettings);
                gatewayClientPort = settings.ClientPort;
                gatewayBackendPort = settings.BackendPort;
            }
            catch
            {
                // A setup action will perform strict validation before changing anything.
            }
        }
        if ((!gatewayClientPort.HasValue || !gatewayBackendPort.HasValue) && migrationFound)
        {
            try
            {
                var state = ReadJson<PortMigrationState>(paths.PortMigrationState);
                gatewayClientPort ??= state.GatewayClientPort > 0 ? state.GatewayClientPort : state.PreviousHttpServerPortNumber;
                gatewayBackendPort ??= state.TargetHttpServerPortNumber;
            }
            catch
            {
                // Corrupt migration data is reported by the selected action; do not guess.
            }
        }

        var pluginInstalled = File.Exists(paths.PluginDll);
        var gatewayInstalled = File.Exists(paths.GatewayExecutable);
        var nativeRuntimePresent = Directory.Exists(paths.NativeDirectory);
        var gatewayDirectoryPresent = Directory.Exists(paths.GatewayDirectory);
        var smdInstalled = migrationFound || pluginInstalled || gatewayInstalled || nativeRuntimePresent || gatewayDirectoryPresent || portSettingsFound;
        var summary = !Environment.Is64BitOperatingSystem
            ? "Dieses Setup unterstützt ausschließlich Windows x64."
            : !File.Exists(paths.SystemXml)
                ? "Emby-Konfiguration wurde im aktuellen Windows-Benutzerprofil nicht gefunden."
                : embyRunning
                    ? "Emby läuft. Installationsaktionen sind erst nach dem Beenden möglich."
                    : smdInstalled
                        ? "Eine SMD-Installation wurde erkannt."
                        : "Emby wurde gefunden; eine neue SMD-Installation ist möglich.";

        return new EmbyEnvironmentStatus(
            Environment.Is64BitOperatingSystem,
            embyRunning,
            paths.ProgramData,
            paths.SystemXml,
            File.Exists(paths.SystemXml),
            httpPort,
            httpsPort,
            gatewayClientPort,
            gatewayBackendPort,
            pluginInstalled,
            gatewayInstalled,
            migrationFound,
            portSettingsFound,
            smdInstalled,
            summary);
    }

    public FirewallPortPreview GetFirewallPortPreview()
    {
        var status = GetEnvironmentStatus();
        var clientPort = status.GatewayClientPort ?? status.ConfiguredHttpPort ?? 8096;
        var backendPort = status.GatewayBackendPort;
        if (!backendPort.HasValue)
        {
            try { backendPort = FindAvailableBackendPort(clientPort, status.ConfiguredHttpsPort); }
            catch { backendPort = null; }
        }
        return new FirewallPortPreview(clientPort, backendPort);
    }

    public SmdConfigurationInfo GetSmdConfigurationInfo()
    {
        var paths = GetPaths();
        var configurationDirectory = Path.Combine(paths.ProgramData, "configurations");
        return new SmdConfigurationInfo(configurationDirectory, FindSmdConfigurationFiles(configurationDirectory));
    }

    public DeploymentResult Execute(
        SetupAction action,
        Action<string> log,
        FirewallChoice firewallChoice = FirewallChoice.Automatic,
        bool deletePluginConfiguration = false)
    {
        ArgumentNullException.ThrowIfNull(log);
        EnsureSupportedWindows(log);

        // Prevent two Setup instances from modifying the same Emby installation concurrently.
        using var mutex = new Mutex(initiallyOwned: false, @"Local\SmartMediaDiscovery.Setup.Installation");
        var ownsMutex = false;
        try
        {
            try
            {
                ownsMutex = mutex.WaitOne(0);
            }
            catch (AbandonedMutexException)
            {
                ownsMutex = true;
                log("Eine vorherige Setup-Instanz wurde unerwartet beendet. Die Installationssperre wurde übernommen; der aktuelle Zustand wird erneut geprüft.");
            }

            if (!ownsMutex)
                throw new InvalidOperationException("Eine andere SMD-Setup-Instanz führt gerade eine Wartungsaktion aus. Bitte warten, bis diese abgeschlossen ist.");

            if (action == SetupAction.Uninstall)
                return Uninstall(log, firewallChoice, deletePluginConfiguration);

            var validation = PackageValidator.Validate(_packagePath);
            if (!validation.Success || validation.Manifest is null)
                throw new InvalidOperationException("Das SMD-Installationspaket ist nicht gültig: " + validation.Message);

            log(validation.Message);
            return action switch
            {
                SetupAction.Install => Deploy(action, validation.Manifest, log, firewallChoice),
                SetupAction.Update => Deploy(action, validation.Manifest, log, firewallChoice),
                SetupAction.Repair => Deploy(action, validation.Manifest, log, firewallChoice),
                _ => throw new ArgumentOutOfRangeException(nameof(action))
            };
        }
        finally
        {
            if (ownsMutex) mutex.ReleaseMutex();
        }
    }

    private DeploymentResult Deploy(SetupAction action, PackageManifest manifest, Action<string> log, FirewallChoice firewallChoice)
    {
        var paths = GetPaths();
        EnsureEmbyStopped();
        EnsureSystemConfiguration(paths);

        var stateExists = File.Exists(paths.PortMigrationState);
        var hasSmdFiles = File.Exists(paths.PluginDll) || File.Exists(paths.GatewayExecutable) ||
                          Directory.Exists(paths.NativeDirectory) || Directory.Exists(paths.GatewayDirectory) ||
                          File.Exists(paths.GatewayPortSettings);
        PortMigrationState? existingState = null;

        if (action == SetupAction.Install && (stateExists || hasSmdFiles))
            throw new InvalidOperationException("Es wurde bereits eine SMD-Installation oder ein Installationsrest gefunden. Bitte 'Aktualisieren' oder 'Reparieren' verwenden. Eine Neuinstallation überschreibt keine vorhandene Installation.");

        if (action is SetupAction.Update or SetupAction.Repair)
        {
            if (!stateExists)
                throw new InvalidOperationException("Für Aktualisieren oder Reparieren wurde keine gültige SMD-Portmigration gefunden. Eine automatische Übernahme ohne Rollback-Daten wird aus Sicherheitsgründen abgebrochen.");
            existingState = ReadJson<PortMigrationState>(paths.PortMigrationState);
            ValidateMigrationState(existingState, paths);
            if (!hasSmdFiles)
                log("Die Portmigration ist vorhanden, aber SMD-Dateien fehlen. Die Wiederherstellung erfolgt aus dem validierten Paket.");
        }

        if (existingState is not null)
        {
            var installedVersion = ParseVersionOrNull(existingState.ProductVersion);
            var packageVersion = ParseVersionOrNull(manifest.ProductVersion);
            if (installedVersion is not null && packageVersion is not null)
            {
                if (action == SetupAction.Update && packageVersion < installedVersion)
                {
                    log($"Hinweis: Es wird bewusst eine ältere SMD-Version installiert ({existingState.ProductVersion} → {manifest.ProductVersion}). Das geprüfte Paket wird auf ausdrücklichen Wunsch trotzdem verwendet.");
                }
                if (action == SetupAction.Repair && packageVersion != installedVersion)
                    throw new InvalidOperationException($"Reparatur erwartet dieselbe Version wie die Installation ({existingState.ProductVersion}). Das Paket hat Version {manifest.ProductVersion}; verwende dafür 'Aktualisieren'.");
            }
        }

        ValidateMinimumEmbyVersion(paths, manifest.MinimumEmbyVersion, log);
        var currentHttpPort = ReadRequiredPort(paths.SystemXml, "HttpServerPortNumber");
        var httpsPort = TryReadPort(paths.SystemXml, "HttpsPortNumber");
        // Stop a leftover SMD Gateway only after the selected action and package state have passed preflight.
        StopOwnedGateway(paths, log);
        var portPlan = CreatePortPlan(paths, currentHttpPort, httpsPort, existingState);
        log($"Portplanung: Gateway-Client {portPlan.ClientPort}, internes Emby-Backend {portPlan.BackendPort}.");

        var timestamp = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", System.Globalization.CultureInfo.InvariantCulture);
        var stageRoot = Path.Combine(Path.GetTempPath(), "SMD-Setup-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stageRoot);
        var systemXmlRunBackup = paths.SystemXml + ".smd-setup-" + timestamp + ".bak";
        string? pluginBackup = null;
        string? managedBackup = null;
        string? nativeBackup = null;
        string? gatewayBackup = null;
        string? migrationBackup = null;
        string? gatewaySettingsBackup = null;
        var legacyBackups = new List<(string Original, string Backup)>();
        var firewallApplied = false;
        var newInstall = existingState is null;
        var pluginExistedBefore = File.Exists(paths.PluginDll);
        var managedSkiaExistedBefore = File.Exists(paths.ManagedSkia);
        var nativeSkiaExistedBefore = File.Exists(paths.NativeSkia);
        var nativeDirectoryExistedBefore = Directory.Exists(paths.NativeDirectory);
        var gatewayExistedBefore = Directory.Exists(paths.GatewayDirectory);
        var portSettingsExistedBefore = File.Exists(paths.GatewayPortSettings);
        var pluginMutationStarted = false;
        var managedSkiaMutationStarted = false;
        var nativeSkiaMutationStarted = false;
        var gatewayMutationStarted = false;
        var gatewayMovedToBackup = false;
        var migrationStateMutationStarted = false;
        var gatewaySettingsMutationStarted = false;

        var replaceManagedSkia = false;
        var replaceNativeSkia = false;
        try
        {
            log("Paketinhalt wird in einen temporären Ordner entpackt …");
            ExtractValidatedPayload(_packagePath, manifest, stageRoot);
            ValidateStagedPayload(stageRoot, manifest, paths);

            // SkiaSharp 2.88.9 is shared runtime code. Do not touch identical files:
            // another process may have the native DLL mapped even though Emby is stopped.
            var stagedManagedSkia = GetStagedPayloadPath(stageRoot, "payload/plugin/" + ManagedSkiaFileName);
            var stagedNativeSkia = GetStagedPayloadPath(stageRoot, "payload/native/x64/" + NativeSkiaFileName);
            replaceManagedSkia = ShouldReplaceSharedDependency(stagedManagedSkia, paths.ManagedSkia, "SkiaSharp.dll", log);
            replaceNativeSkia = ShouldReplaceSharedDependency(stagedNativeSkia, paths.NativeSkia, "native Skia-DLL", log);

            Directory.CreateDirectory(paths.PluginDirectory);
            Directory.CreateDirectory(Path.GetDirectoryName(paths.NativeSkia)!);
            Directory.CreateDirectory(Path.GetDirectoryName(paths.GatewayDirectory)!);

            File.Copy(paths.SystemXml, systemXmlRunBackup, overwrite: false);
            if (File.Exists(paths.PortMigrationState))
            {
                migrationBackup = paths.PortMigrationState + ".setup-backup-" + timestamp;
                File.Copy(paths.PortMigrationState, migrationBackup, overwrite: false);
            }
            if (File.Exists(paths.GatewayPortSettings))
            {
                gatewaySettingsBackup = paths.GatewayPortSettings + ".setup-backup-" + timestamp;
                File.Copy(paths.GatewayPortSettings, gatewaySettingsBackup, overwrite: false);
            }

            pluginBackup = BackupFileIfPresent(paths.PluginDll, timestamp);
            if (replaceManagedSkia) managedBackup = BackupFileIfPresent(paths.ManagedSkia, timestamp);
            if (replaceNativeSkia) nativeBackup = BackupFileIfPresent(paths.NativeSkia, timestamp);
            if (gatewayExistedBefore)
            {
                gatewayBackup = paths.GatewayDirectory + ".backup-" + timestamp;
                Directory.Move(paths.GatewayDirectory, gatewayBackup);
                gatewayMovedToBackup = true;
                log("Vorhandener Gateway wurde als Update-Sicherung verschoben.");
            }

            MoveLegacyRootDependencies(paths.PluginDirectory, timestamp, legacyBackups, log);

            log("Plugin und Skia-Abhängigkeiten werden installiert …");
            CopyFileFromStage(stageRoot, "payload/plugin/" + PluginFileName, paths.PluginDll);
            pluginMutationStarted = true;
            if (replaceManagedSkia)
            {
                CopyFileFromStage(stageRoot, "payload/plugin/" + ManagedSkiaFileName, paths.ManagedSkia);
                managedSkiaMutationStarted = true;
            }
            if (replaceNativeSkia)
            {
                CopyFileFromStage(stageRoot, "payload/native/x64/" + NativeSkiaFileName, paths.NativeSkia);
                nativeSkiaMutationStarted = true;
            }

            log("Eigenständiger SMD Gateway wird installiert …");
            gatewayMutationStarted = true;
            var stagedGateway = Path.Combine(stageRoot, "payload", "gateway");
            CopyDirectory(stagedGateway, paths.GatewayDirectory);

            VerifyInstalledPayload(stageRoot, paths, manifest);
            migrationStateMutationStarted = true;
            EnsureMigrationState(paths, existingState, portPlan, timestamp, systemXmlRunBackup, manifest.ProductVersion, newInstall, log);
            gatewaySettingsMutationStarted = true;
            SaveGatewayPortSettings(paths.GatewayPortSettings, portPlan.ClientPort, portPlan.BackendPort, manifest.ProductVersion);
            VerifyMigrationConfiguration(paths, systemXmlRunBackup, portPlan, manifest.ProductVersion);
            if (newInstall) log("Ursprüngliche Emby-system.xml und Rollback-Daten wurden gesichert.");

            if (firewallChoice == FirewallChoice.Automatic)
            {
                log("Windows-Firewallregeln werden eingerichtet und geprüft. Die zuvor angezeigte Erklärung hat die Administratorabfrage angekündigt …");
                FirewallManager.Apply(portPlan.ClientPort, portPlan.BackendPort, log);
                firewallApplied = true;
            }
            else
            {
                log($"Automatische Firewall-Einrichtung wurde auf Wunsch übersprungen. Es wurden keine Firewallregeln angelegt oder geändert. Manuell erforderlich: TCP {portPlan.ClientPort} eingehend erlauben und TCP {portPlan.BackendPort} eingehend sperren. Den Backend-Port nicht im Router freigeben.");
            }
            log("Installationsdateien, SHA-256-Prüfsummen und Portkonfiguration wurden abschließend geprüft.");
        }
        catch (Exception installException)
        {
            log("Installation fehlgeschlagen. Der vorherige Zustand wird wiederhergestellt …");
            var rollbackErrors = new List<string>();
            TryRollback(() =>
            {
                if (File.Exists(systemXmlRunBackup)) File.Copy(systemXmlRunBackup, paths.SystemXml, overwrite: true);
            }, "Emby-system.xml", rollbackErrors);

            if (pluginMutationStarted)
                TryRollback(() => RestoreOriginalFile(paths.PluginDll, pluginExistedBefore, pluginBackup), "Plugin-DLL", rollbackErrors);
            if (managedSkiaMutationStarted)
                TryRollback(() => RestoreOriginalFile(paths.ManagedSkia, managedSkiaExistedBefore, managedBackup), "SkiaSharp.dll", rollbackErrors);
            if (nativeSkiaMutationStarted)
                TryRollback(() => RestoreOriginalFile(paths.NativeSkia, nativeSkiaExistedBefore, nativeBackup), "native Skia-DLL", rollbackErrors);
            if (!nativeDirectoryExistedBefore)
                TryRollback(() => RemoveEmptyDirectoryChain(Path.GetDirectoryName(paths.NativeSkia)!, paths.NativeDirectory), "leeres natives Skia-Verzeichnis", rollbackErrors);
            if (gatewayMutationStarted || gatewayMovedToBackup)
                TryRollback(() =>
                {
                    if (gatewayMutationStarted && Directory.Exists(paths.GatewayDirectory)) Directory.Delete(paths.GatewayDirectory, recursive: true);
                    if (gatewayMovedToBackup && gatewayBackup is not null && Directory.Exists(gatewayBackup)) Directory.Move(gatewayBackup, paths.GatewayDirectory);
                }, "Gateway", rollbackErrors);
            foreach (var legacy in legacyBackups.AsEnumerable().Reverse())
            {
                TryRollback(() =>
                {
                    if (File.Exists(legacy.Backup)) File.Move(legacy.Backup, legacy.Original, overwrite: true);
                }, Path.GetFileName(legacy.Original), rollbackErrors);
            }
            if (migrationStateMutationStarted)
                TryRollback(() => RestoreOriginalFile(paths.PortMigrationState, stateExists, migrationBackup), "Portmigrationsdatei", rollbackErrors);
            if (gatewaySettingsMutationStarted)
                TryRollback(() => RestoreOriginalFile(paths.GatewayPortSettings, portSettingsExistedBefore, gatewaySettingsBackup), "Gateway-Portdatei", rollbackErrors);

            if (firewallApplied && newInstall)
            {
                TryRollback(() => FirewallManager.Remove(portPlan.ClientPort, portPlan.BackendPort, log), "Firewallregeln", rollbackErrors);
            }

            if (rollbackErrors.Count == 0)
                log("Rollback wurde ohne gemeldete Zusatzfehler abgeschlossen.");
            else
                log("WARNUNG: Beim Rollback sind zusätzliche Fehler aufgetreten: " + string.Join("; ", rollbackErrors));

            throw new InvalidOperationException(
                rollbackErrors.Count == 0
                    ? "Die Installation ist fehlgeschlagen. Der vorherige Zustand wurde wiederhergestellt. Ursache: " + installException.Message
                    : "Die Installation ist fehlgeschlagen. Beim Rollback gab es Zusatzfehler: " + string.Join("; ", rollbackErrors) + ". Ursprünglicher Fehler: " + installException.Message,
                installException);
        }
        finally
        {
            try
            {
                if (Directory.Exists(stageRoot)) Directory.Delete(stageRoot, recursive: true);
            }
            catch (Exception ex)
            {
                log("Hinweis: Temporärer Setup-Ordner konnte nicht vollständig entfernt werden: " + ex.Message);
            }
        }

        var actionName = action switch
        {
            SetupAction.Install => "Neuinstallation",
            SetupAction.Update => "Aktualisierung",
            SetupAction.Repair => "Reparatur",
            _ => "Installation"
        };
        var message = $"{actionName} von SMD {manifest.ProductVersion} erfolgreich. Gateway-Port {portPlan.ClientPort}, internes Emby-Backend {portPlan.BackendPort}.";
        log(message);
        log("Emby PublicPort wurde nicht geändert. Die Routerfreigabe muss weiterhin auf den Gateway-Client-Port zeigen.");
        log("Gespeicherte SMD-Konfiguration und API-Schlüssel wurden nicht verändert.");
        if (firewallChoice == FirewallChoice.Manual)
        {
            var warning = $"Automatische Firewall-Einrichtung wurde übersprungen. Bitte TCP {portPlan.ClientPort} eingehend erlauben und TCP {portPlan.BackendPort} eingehend sperren. Den Backend-Port nicht im Router freigeben.";
            message += " " + warning;
            log(warning);
        }
        return new DeploymentResult(action, manifest.ProductVersion, portPlan.ClientPort, portPlan.BackendPort, message);
    }

    private DeploymentResult Uninstall(Action<string> log, FirewallChoice firewallChoice, bool deletePluginConfiguration)
    {
        var paths = GetPaths();
        EnsureEmbyStopped();
        EnsureSystemConfiguration(paths);

        if (!File.Exists(paths.PortMigrationState))
            throw new InvalidOperationException("PortMigration.json fehlt. Ohne die gespeicherten ursprünglichen Emby-Werte kann der Installer den Port nicht sicher zurücksetzen. Es wurde nichts entfernt.");

        var state = ReadJson<PortMigrationState>(paths.PortMigrationState);
        ValidateMigrationState(state, paths);
        var currentPort = ReadRequiredPort(paths.SystemXml, "HttpServerPortNumber");
        if (currentPort != state.TargetHttpServerPortNumber && currentPort != state.PreviousHttpServerPortNumber)
            throw new InvalidOperationException($"Emby verwendet aktuell HTTP-Port {currentPort}. Erwartet wird der SMD-Backend-Port {state.TargetHttpServerPortNumber} oder der ursprüngliche Port {state.PreviousHttpServerPortNumber}. Aus Sicherheitsgründen wurde nichts deinstalliert.");

        var configurationInfo = GetSmdConfigurationInfo();
        var configurationFilesToDelete = deletePluginConfiguration
            ? configurationInfo.Files.ToArray()
            : Array.Empty<string>();

        var settings = new GatewayPortSettings
        {
            ClientPort = state.GatewayClientPort > 0 ? state.GatewayClientPort : state.PreviousHttpServerPortNumber,
            BackendPort = state.TargetHttpServerPortNumber
        };
        ValidatePorts(settings.ClientPort, settings.BackendPort);
        if (File.Exists(paths.GatewayPortSettings))
        {
            try
            {
                var savedSettings = ReadJson<GatewayPortSettings>(paths.GatewayPortSettings);
                if (savedSettings.ClientPort != settings.ClientPort || savedSettings.BackendPort != settings.BackendPort)
                    log("Hinweis: gateway-ports.json und PortMigration.json unterscheiden sich. Für die Rücknahme werden die Rollbackwerte aus PortMigration.json verwendet.");
            }
            catch (Exception ex)
            {
                log("Hinweis: gateway-ports.json ist nicht lesbar. Die Firewall-Ports werden aus PortMigration.json rekonstruiert. " + ex.Message);
            }
        }

        StopOwnedGateway(paths, log);
        var timestamp = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", System.Globalization.CultureInfo.InvariantCulture);
        var systemBackup = paths.SystemXml + ".smd-uninstall-" + timestamp + ".bak";
        string? pluginMoved = null;
        string? nativeMoved = null;
        string? gatewayMoved = null;
        var stateBackup = paths.PortMigrationState + ".uninstalled-" + timestamp;
        var settingsBackup = File.Exists(paths.GatewayPortSettings) ? paths.GatewayPortSettings + ".uninstalled-" + timestamp : null;

        try
        {
            File.Copy(paths.SystemXml, systemBackup, overwrite: false);
            pluginMoved = MoveFileToUninstalledBackup(paths.PluginDll, timestamp);
            nativeMoved = MoveDirectoryToUninstalledBackup(paths.NativeDirectory, timestamp);
            gatewayMoved = MoveDirectoryToUninstalledBackup(paths.GatewayDirectory, timestamp);
            if (currentPort == state.TargetHttpServerPortNumber)
            {
                var document = XDocument.Load(paths.SystemXml, LoadOptions.PreserveWhitespace);
                RestoreXmlValue(document, "HttpServerPortNumber", true, state.PreviousHttpServerPortNumber.ToString(System.Globalization.CultureInfo.InvariantCulture));
                RestoreXmlValue(document, "IsBehindProxy", state.PreviousIsBehindProxyPresent, state.PreviousIsBehindProxy);
                RestoreXmlValue(document, "ProxyHeaderMode", state.PreviousProxyHeaderModePresent, state.PreviousProxyHeaderMode);
                RestoreXmlValue(document, "EnableUPnP", state.PreviousEnableUPnPPresent, state.PreviousEnableUPnP);
                SaveXmlAtomically(document, paths.SystemXml);
            }

            File.Move(paths.PortMigrationState, stateBackup, overwrite: false);
            if (File.Exists(paths.GatewayPortSettings)) File.Move(paths.GatewayPortSettings, settingsBackup!, overwrite: false);
        }
        catch (Exception ex)
        {
            log("Deinstallation wurde nicht vollständig abgeschlossen. Der vorherige Zustand wird wiederhergestellt …");
            try
            {
                if (File.Exists(systemBackup)) File.Copy(systemBackup, paths.SystemXml, overwrite: true);
                RestoreMovedFile(pluginMoved);
                RestoreMovedDirectory(nativeMoved);
                RestoreMovedDirectory(gatewayMoved);
                if (File.Exists(stateBackup) && !File.Exists(paths.PortMigrationState)) File.Move(stateBackup, paths.PortMigrationState);
                if (settingsBackup is not null && File.Exists(settingsBackup) && !File.Exists(paths.GatewayPortSettings)) File.Move(settingsBackup, paths.GatewayPortSettings);
                log("Rollback der Deinstallation abgeschlossen.");
            }
            catch (Exception rollbackException)
            {
                log("KRITISCH: Rollback der Deinstallation hatte einen Fehler: " + rollbackException.Message);
            }
            throw new InvalidOperationException("Deinstallation fehlgeschlagen: " + ex.Message, ex);
        }

        log($"Emby-HTTP-Port wurde auf {state.PreviousHttpServerPortNumber} zurückgestellt (sofern zuvor migriert). PublicPort blieb unverändert.");
        log("SMD-Plugin, native Laufzeit und Gateway wurden entfernt und als Sicherheitskopien behalten.");
        log("SkiaSharp.dll im Plugin-Ordner bleibt erhalten.");

        string? firewallWarning = null;
        if (firewallChoice == FirewallChoice.Automatic)
        {
            try
            {
                FirewallManager.Remove(settings.ClientPort, settings.BackendPort, log);
            }
            catch (Exception ex)
            {
                firewallWarning = "Die SMD-Firewallregeln konnten nicht automatisch entfernt werden und müssen manuell geprüft werden.";
                log("WARNUNG: SMD-Firewallregeln konnten nicht automatisch entfernt werden: " + ex.Message);
                log("Die SMD-Dateien wurden trotzdem entfernt. Firewallregeln können später manuell entfernt werden.");
            }
        }
        else
        {
            firewallWarning = "Die SMD-Firewallregeln wurden auf Wunsch nicht entfernt. Sie bleiben in Windows bestehen und können später manuell gelöscht werden.";
            log("Die automatische Entfernung der SMD-Firewallregeln wurde auf Wunsch übersprungen. Vorhandene Regeln bleiben unverändert bestehen.");
        }

        string? configurationWarning = null;
        if (deletePluginConfiguration)
        {
            if (configurationFilesToDelete.Length == 0)
            {
                log("Es wurde keine SMD-Konfigurationsdatei eindeutig erkannt. Aus Sicherheitsgründen wurde keine Konfigurationsdatei gelöscht.");
                configurationWarning = "Es wurde keine SMD-Konfigurationsdatei eindeutig erkannt; die Einstellungen wurden deshalb nicht gelöscht.";
            }
            else
            {
                var deletionFailures = new List<string>();
                foreach (var configurationFile in configurationFilesToDelete)
                {
                    try
                    {
                        if (File.Exists(configurationFile)) File.Delete(configurationFile);
                        log("SMD-Konfigurationsdatei gelöscht: " + configurationFile);
                    }
                    catch (Exception ex)
                    {
                        deletionFailures.Add(Path.GetFileName(configurationFile) + ": " + ex.Message);
                        log("WARNUNG: SMD-Konfigurationsdatei konnte nicht gelöscht werden: " + configurationFile + " – " + ex.Message);
                    }
                }
                if (deletionFailures.Count > 0)
                {
                    configurationWarning = "Einige SMD-Einstellungen konnten nicht gelöscht werden: " + string.Join("; ", deletionFailures);
                }
                else
                {
                    log("Die erkannten SMD-Einstellungen, API-Schlüssel und MDBList-Listen wurden aus Embys Konfigurationsordner entfernt.");
                }
            }
        }
        else
        {
            log("SMD-Plugin-Konfiguration, API-Schlüssel und gespeicherte MDBList-Listen bleiben erhalten.");
            log("Konfigurationsspeicherort: " + configurationInfo.DirectoryPath);
        }

        var removedVersion = string.IsNullOrWhiteSpace(state.ProductVersion) ? "unbekannte Version" : state.ProductVersion;
        var message = $"Smart Media Discovery {removedVersion} wurde deinstalliert. Die ursprüngliche Emby-Portkonfiguration wurde wiederhergestellt.";
        message += deletePluginConfiguration
            ? " Die Löschung der erkannten SMD-Konfiguration wurde angefordert."
            : " Einstellungen, API-Schlüssel und MDBList-Listen bleiben erhalten.";
        if (firewallWarning is not null) message += " " + firewallWarning;
        if (configurationWarning is not null) message += " " + configurationWarning;
        log(message);
        return new DeploymentResult(SetupAction.Uninstall, removedVersion, settings.ClientPort, settings.BackendPort, message);
    }

    private static IReadOnlyList<string> FindSmdConfigurationFiles(string configurationDirectory)
    {
        if (!Directory.Exists(configurationDirectory)) return Array.Empty<string>();

        var knownMarkers = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "RadarrUrl", "RadarrApiKey", "SonarrUrl", "SonarrApiKey", "LidarrUrl", "LidarrApiKey",
            "MDBListApiKey", "MDBListUrls", "MDBListSeriesUrls", "MDBListMixedUrls", "EmbyApiKey",
            "SearchGatewayPort", "SearchGatewayBackendPort", "SearchGatewayEnabled", "TraktClientId"
        };
        var keyOrListMarkers = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "RadarrApiKey", "SonarrApiKey", "LidarrApiKey", "MDBListApiKey", "EmbyApiKey",
            "MDBListUrls", "MDBListSeriesUrls", "MDBListMixedUrls"
        };
        var results = new List<string>();
        foreach (var file in Directory.EnumerateFiles(configurationDirectory, "*.xml", SearchOption.TopDirectoryOnly))
        {
            try
            {
                var info = new FileInfo(file);
                if (info.Length <= 0 || info.Length > 10 * 1024 * 1024) continue;
                var document = XDocument.Load(file, LoadOptions.None);
                var elementNames = document.Root?.DescendantsAndSelf().Select(element => element.Name.LocalName) ?? Enumerable.Empty<string>();
                var markers = elementNames.Where(knownMarkers.Contains).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                var hasApiOrListMarker = markers.Any(keyOrListMarkers.Contains);
                var fileName = Path.GetFileName(file);
                var isKnownSmdName = fileName.Equals("SmartMediaDiscovery.ChannelPoC.xml", StringComparison.OrdinalIgnoreCase) ||
                                     fileName.Equals("D3BEA41C-58E1-46A8-83D1-2DE640A19D5C.xml", StringComparison.OrdinalIgnoreCase);

                // Require a strong combination of SMD-specific settings; never delete an arbitrary Emby XML file.
                if ((isKnownSmdName && markers.Length >= 1) || (markers.Length >= 4 && hasApiOrListMarker && markers.Contains("SearchGatewayPort", StringComparer.OrdinalIgnoreCase)))
                    results.Add(Path.GetFullPath(file));
            }
            catch
            {
                // Unreadable or invalid XML is never selected for deletion.
            }
        }
        return results.OrderBy(path => path, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private static Version? ParseVersionOrNull(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var candidate = value.Split('+', '-', ' ')[0];
        return Version.TryParse(candidate, out var version) ? version : null;
    }

    private static void ValidateMinimumEmbyVersion(InstallPaths paths, string minimumVersionText, Action<string> log)
    {
        var minimumVersion = ParseVersionOrNull(minimumVersionText);
        if (minimumVersion is null)
        {
            log("Hinweis: Mindest-Emby-Version im Paketmanifest ist nicht lesbar; die vorhandene Emby-Konfiguration wird zusätzlich geprüft.");
            return;
        }

        var embyRoot = Directory.GetParent(paths.ProgramData)?.FullName;
        var candidates = new List<string>();
        if (!string.IsNullOrWhiteSpace(embyRoot))
        {
            candidates.Add(Path.Combine(embyRoot, "system", "EmbyServer.dll"));
            candidates.Add(Path.Combine(embyRoot, "system", "EmbyServer.exe"));
        }
        if (!string.IsNullOrWhiteSpace(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)))
        {
            candidates.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Emby-Server", "system", "EmbyServer.dll"));
            candidates.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Emby-Server", "system", "EmbyServer.exe"));
        }

        foreach (var candidate in candidates.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!File.Exists(candidate)) continue;
            var versionText = FileVersionInfo.GetVersionInfo(candidate).ProductVersion;
            var actualVersion = ParseVersionOrNull(versionText) ?? ParseVersionOrNull(FileVersionInfo.GetVersionInfo(candidate).FileVersion);
            if (actualVersion is null)
            {
                log("Hinweis: Emby-Datei wurde gefunden, aber ihre Version konnte nicht gelesen werden: " + candidate);
                return;
            }
            if (actualVersion < minimumVersion)
                throw new InvalidOperationException($"Installierte Emby-Version {actualVersion} ist älter als die vom Paket geforderte Mindestversion {minimumVersion}.");
            log($"Emby-Version {actualVersion} erkannt (Mindestversion {minimumVersion}).");
            return;
        }

        log($"Hinweis: Emby-Version konnte nicht direkt aus der Programmdatei gelesen werden. Die Emby-Konfiguration ist vorhanden; Mindestversion laut Paket: {minimumVersion}.");
    }

    private static void EnsureSupportedWindows(Action<string> log)
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("SMD Setup kann nur unter Windows ausgeführt werden.");
        if (!Environment.Is64BitOperatingSystem)
            throw new PlatformNotSupportedException("Smart Media Discovery unterstützt ausschließlich Windows x64.");
        log("Windows x64 erkannt.");
    }

    private static void EnsureEmbyStopped()
    {
        if (IsProcessRunning("EmbyServer"))
            throw new InvalidOperationException("Bitte Emby Server vollständig beenden und die Setup-Aktion erneut starten.");
    }

    private static bool IsProcessRunning(string processName)
    {
        foreach (var process in Process.GetProcessesByName(processName))
        {
            using (process)
            {
                try
                {
                    if (!process.HasExited) return true;
                }
                catch (InvalidOperationException) { }
            }
        }
        return false;
    }

    private static InstallPaths GetPaths()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        if (string.IsNullOrWhiteSpace(appData))
            throw new InvalidOperationException("Das Windows-AppData-Verzeichnis konnte nicht ermittelt werden.");

        var programData = Path.Combine(appData, "Emby-Server", "programdata");
        var pluginDirectory = Path.Combine(programData, "plugins");
        var smdDirectory = Path.Combine(programData, "SmartMediaDiscovery");
        var gatewayDirectory = Path.Combine(smdDirectory, "SearchGateway");
        return new InstallPaths(
            programData,
            pluginDirectory,
            Path.Combine(pluginDirectory, PluginFileName),
            Path.Combine(pluginDirectory, ManagedSkiaFileName),
            Path.Combine(programData, "SmartMediaDiscovery.ChannelPoC.Native"),
            Path.Combine(programData, "SmartMediaDiscovery.ChannelPoC.Native", "x64", NativeSkiaFileName),
            smdDirectory,
            gatewayDirectory,
            Path.Combine(gatewayDirectory, GatewayExeName),
            Path.Combine(smdDirectory, "PortMigration.json"),
            Path.Combine(smdDirectory, "gateway-ports.json"),
            Path.Combine(programData, "config", "system.xml"));
    }

    private static void EnsureSystemConfiguration(InstallPaths paths)
    {
        if (!File.Exists(paths.SystemXml))
            throw new FileNotFoundException("Emby-system.xml wurde im aktuellen Windows-Benutzerprofil nicht gefunden. Der Installer nimmt keine Pfade an und hat nichts geändert.", paths.SystemXml);
    }

    private static int? TryReadPort(string systemXmlPath, string elementName)
    {
        if (!File.Exists(systemXmlPath)) return null;
        try
        {
            var text = ReadXmlValue(XDocument.Load(systemXmlPath), elementName);
            return int.TryParse(text, out var port) && port is >= MinimumPort and <= MaximumPort ? port : null;
        }
        catch { return null; }
    }

    private static int ReadRequiredPort(string systemXmlPath, string elementName)
    {
        var text = ReadXmlValue(XDocument.Load(systemXmlPath), elementName);
        if (!int.TryParse(text, out var port) || port is < MinimumPort or > MaximumPort)
            throw new InvalidDataException($"Embys XML-Eintrag {elementName} enthält keinen gültigen TCP-Port: '{text}'.");
        return port;
    }

    private static string? ReadXmlValue(XDocument document, string name)
    {
        var nodes = document.Descendants().Where(x => x.Name.LocalName == name).ToArray();
        if (nodes.Length > 1) throw new InvalidDataException($"Emby-system.xml enthält {name} mehrfach.");
        return nodes.Length == 0 ? null : nodes[0].Value;
    }

    private static XElement? FindUniqueXmlElement(XDocument document, string name)
    {
        var nodes = document.Descendants().Where(x => x.Name.LocalName == name).ToArray();
        if (nodes.Length > 1) throw new InvalidDataException($"Emby-system.xml enthält {name} mehrfach.");
        return nodes.FirstOrDefault();
    }

    private static void SetXmlValue(XDocument document, string name, string value)
    {
        var element = FindUniqueXmlElement(document, name);
        if (element is null)
        {
            if (document.Root is null) throw new InvalidDataException("Emby-system.xml enthält kein Wurzelelement.");
            document.Root.Add(new XElement(name, value));
        }
        else
        {
            element.Value = value;
        }
    }

    private static void RestoreXmlValue(XDocument document, string name, bool wasPresent, string? previousValue)
    {
        var element = FindUniqueXmlElement(document, name);
        if (wasPresent)
        {
            if (element is null)
            {
                if (document.Root is null) throw new InvalidDataException("Emby-system.xml enthält kein Wurzelelement.");
                document.Root.Add(new XElement(name, previousValue ?? string.Empty));
            }
            else
            {
                element.Value = previousValue ?? string.Empty;
            }
        }
        else if (element is not null)
        {
            element.Remove();
        }
    }

    private static void SaveXmlAtomically(XDocument document, string path)
    {
        var temporary = path + ".smd-setup-tmp";
        var settings = new XmlWriterSettings
        {
            Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            Indent = false,
            OmitXmlDeclaration = document.Declaration is null
        };
        try
        {
            using (var writer = XmlWriter.Create(temporary, settings))
                document.Save(writer);
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }

    private static (int ClientPort, int BackendPort) CreatePortPlan(
        InstallPaths paths,
        int currentHttpPort,
        int? httpsPort,
        PortMigrationState? existingState)
    {
        if (existingState is not null)
        {
            var clientPort = existingState.GatewayClientPort > 0
                ? existingState.GatewayClientPort
                : existingState.PreviousHttpServerPortNumber;
            var backendPort = existingState.TargetHttpServerPortNumber;

            ValidatePorts(clientPort, backendPort);
            if (currentHttpPort != backendPort && currentHttpPort != existingState.PreviousHttpServerPortNumber)
                throw new InvalidOperationException($"Emby verwendet aktuell HTTP-Port {currentHttpPort}. Die gespeicherte SMD-Portmigration erwartet {existingState.PreviousHttpServerPortNumber} oder {backendPort}. Eine manuelle Portänderung wird nicht überschrieben.");
            if (httpsPort == clientPort || httpsPort == backendPort)
                throw new InvalidOperationException("Ein gespeicherter SMD-Port kollidiert mit Embys lokalem HTTPS-Port. Bitte die Portkonfiguration manuell prüfen.");
            EnsurePortAvailable(clientPort, "Gateway-Client-Port");
            EnsurePortAvailable(backendPort, "internes Emby-Backend");
            return (clientPort, backendPort);
        }

        if (File.Exists(paths.PluginDll) || File.Exists(paths.GatewayExecutable) ||
            Directory.Exists(paths.NativeDirectory) || Directory.Exists(paths.GatewayDirectory) ||
            File.Exists(paths.GatewayPortSettings))
            throw new InvalidOperationException("SMD-Dateien sind bereits vorhanden, aber PortMigration.json fehlt. Bitte zuerst die Installation prüfen oder wiederherstellen.");
        if (httpsPort == currentHttpPort)
            throw new InvalidOperationException("Embys HTTP- und lokaler HTTPS-Port sind identisch. SMD kann diese Portkonfiguration nicht sicher übernehmen.");

        EnsurePortAvailable(currentHttpPort, "bisheriger Emby-HTTP-Port / Gateway-Client-Port");
        var backend = FindAvailableBackendPort(currentHttpPort, httpsPort);
        return (currentHttpPort, backend);
    }

    private static int FindAvailableBackendPort(int clientPort, int? httpsPort)
    {
        for (var candidate = 8097; candidate <= MaximumPort; candidate++)
        {
            if (candidate == clientPort || candidate == httpsPort) continue;
            if (IsPortAvailable(candidate)) return candidate;
        }
        throw new InvalidOperationException("Es konnte kein freier TCP-Port für das interne Emby-Backend gefunden werden.");
    }

    private static void EnsurePortAvailable(int port, string description)
    {
        if (!IsPortAvailable(port))
            throw new InvalidOperationException($"Der vorgesehene {description} TCP {port} ist belegt. Bitte den belegenden Prozess prüfen; es wurde nichts verändert.");
    }

    private static bool IsPortAvailable(int port)
    {
        TcpListener? listener = null;
        try
        {
            listener = new TcpListener(IPAddress.Any, port);
            listener.Server.ExclusiveAddressUse = true;
            listener.Start();
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
        finally
        {
            listener?.Stop();
        }
    }

    private static void ValidatePorts(int clientPort, int backendPort)
    {
        if (clientPort is < MinimumPort or > MaximumPort || backendPort is < MinimumPort or > MaximumPort || clientPort == backendPort)
            throw new InvalidDataException("Gateway-Client-Port und internes Emby-Backend enthalten ungültige oder identische Werte.");
    }

    private static void ValidateMigrationState(PortMigrationState state, InstallPaths paths)
    {
        if (state.PreviousHttpServerPortNumber is < MinimumPort or > MaximumPort ||
            state.TargetHttpServerPortNumber is < MinimumPort or > MaximumPort)
            throw new InvalidDataException("PortMigration.json enthält ungültige HTTP-Portwerte.");
        var clientPort = state.GatewayClientPort > 0 ? state.GatewayClientPort : state.PreviousHttpServerPortNumber;
        ValidatePorts(clientPort, state.TargetHttpServerPortNumber);
        if (!string.IsNullOrWhiteSpace(state.SystemXmlPath) &&
            !string.Equals(Path.GetFullPath(state.SystemXmlPath), Path.GetFullPath(paths.SystemXml), StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("PortMigration.json verweist auf eine andere Emby-system.xml als die aktuell erkannte Installation.");
    }

    private static void EnsureMigrationState(
        InstallPaths paths,
        PortMigrationState? existingState,
        (int ClientPort, int BackendPort) plan,
        string timestamp,
        string currentRunBackup,
        string productVersion,
        bool newInstall,
        Action<string> log)
    {
        var document = XDocument.Load(paths.SystemXml, LoadOptions.PreserveWhitespace);
        var currentPort = ReadRequiredPort(paths.SystemXml, "HttpServerPortNumber");
        PortMigrationState state;

        if (newInstall)
        {
            state = new PortMigrationState
            {
                SchemaVersion = 2,
                ProductVersion = productVersion,
                CreatedUtc = DateTime.UtcNow.ToString("O"),
                SystemXmlPath = paths.SystemXml,
                BackupPath = currentRunBackup,
                PreviousHttpServerPortNumber = currentPort,
                GatewayClientPort = plan.ClientPort,
                TargetHttpServerPortNumber = plan.BackendPort,
                PreviousIsBehindProxyPresent = FindUniqueXmlElement(document, "IsBehindProxy") is not null,
                PreviousIsBehindProxy = ReadXmlValue(document, "IsBehindProxy"),
                PreviousProxyHeaderModePresent = FindUniqueXmlElement(document, "ProxyHeaderMode") is not null,
                PreviousProxyHeaderMode = ReadXmlValue(document, "ProxyHeaderMode"),
                PreviousEnableUPnPPresent = FindUniqueXmlElement(document, "EnableUPnP") is not null,
                PreviousEnableUPnP = ReadXmlValue(document, "EnableUPnP")
            };
            log($"Ursprünglicher HTTP-Port {currentPort} und Proxy-/UPnP-Werte werden für das Rollback gespeichert.");
        }
        else
        {
            state = existingState ?? throw new InvalidOperationException("Vorhandene Portmigration fehlt.");
            state.SchemaVersion = 2;
            state.ProductVersion = productVersion;
            state.GatewayClientPort = plan.ClientPort;
            if (currentPort != plan.BackendPort && currentPort != state.PreviousHttpServerPortNumber)
                throw new InvalidOperationException("Die aktuelle Emby-Portkonfiguration stimmt nicht mit der gespeicherten SMD-Portmigration überein.");
        }

        if (currentPort == state.PreviousHttpServerPortNumber)
            SetXmlValue(document, "HttpServerPortNumber", plan.BackendPort.ToString(System.Globalization.CultureInfo.InvariantCulture));
        SetXmlValue(document, "IsBehindProxy", "true");
        SetXmlValue(document, "ProxyHeaderMode", "LanAddressesOnly");
        SetXmlValue(document, "EnableUPnP", "false");

        SaveJsonAtomically(paths.PortMigrationState, state);
        SaveXmlAtomically(document, paths.SystemXml);
        log($"Emby wurde hinter den SMD Gateway verschoben: Client {plan.ClientPort} → Backend {plan.BackendPort}. PublicPort blieb unverändert.");
    }

    private static void VerifyMigrationConfiguration(
        InstallPaths paths,
        string originalSystemXmlBackup,
        (int ClientPort, int BackendPort) portPlan,
        string productVersion)
    {
        var state = ReadJson<PortMigrationState>(paths.PortMigrationState);
        var settings = ReadJson<GatewayPortSettings>(paths.GatewayPortSettings);
        ValidateMigrationState(state, paths);

        if (state.GatewayClientPort != portPlan.ClientPort ||
            state.TargetHttpServerPortNumber != portPlan.BackendPort ||
            !string.Equals(state.ProductVersion, productVersion, StringComparison.Ordinal))
            throw new InvalidDataException("Die gespeicherte PortMigration.json stimmt nicht mit der geplanten Installation überein.");

        if (settings.ClientPort != portPlan.ClientPort ||
            settings.BackendPort != portPlan.BackendPort ||
            !string.Equals(settings.ProductVersion, productVersion, StringComparison.Ordinal))
            throw new InvalidDataException("Die gespeicherte gateway-ports.json stimmt nicht mit der geplanten Installation überein.");

        var currentDocument = XDocument.Load(paths.SystemXml);
        if (ReadRequiredPort(paths.SystemXml, "HttpServerPortNumber") != portPlan.BackendPort ||
            !string.Equals(ReadXmlValue(currentDocument, "IsBehindProxy"), "true", StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(ReadXmlValue(currentDocument, "ProxyHeaderMode"), "LanAddressesOnly", StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(ReadXmlValue(currentDocument, "EnableUPnP"), "false", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Embys system.xml enthält nach der Portmigration nicht die erwartete Gateway-Konfiguration.");

        var originalDocument = XDocument.Load(originalSystemXmlBackup);
        var originalPublicPort = ReadXmlValue(originalDocument, "PublicPort");
        var currentPublicPort = ReadXmlValue(currentDocument, "PublicPort");
        if (!string.Equals(originalPublicPort, currentPublicPort, StringComparison.Ordinal))
            throw new InvalidDataException("Embys PublicPort wurde unerwartet verändert. Die Installation wird zurückgerollt.");
    }

    private static void SaveGatewayPortSettings(string path, int clientPort, int backendPort, string productVersion)
    {
        var settings = new GatewayPortSettings
        {
            SchemaVersion = 1,
            ProductVersion = productVersion,
            ClientPort = clientPort,
            BackendPort = backendPort,
            UpdatedUtc = DateTime.UtcNow.ToString("O")
        };
        SaveJsonAtomically(path, settings);
    }

    private static T ReadJson<T>(string path)
    {
        var bytes = File.ReadAllBytes(path);
        var offset = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
        return JsonSerializer.Deserialize<T>(bytes.AsSpan(offset), JsonOptions)
            ?? throw new InvalidDataException($"JSON-Datei ist leer oder ungültig: {path}");
    }

    private static void SaveJsonAtomically<T>(string path, T value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            var json = JsonSerializer.Serialize(value, JsonOptions);
            File.WriteAllText(temporary, json, new UTF8Encoding(false));
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }

    private static void ExtractValidatedPayload(string packagePath, PackageManifest manifest, string stageRoot)
    {
        using var archive = ZipFile.OpenRead(packagePath);
        var archiveEntries = archive.Entries
            .GroupBy(entry => NormalizeArchivePath(entry.FullName), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.Single(), StringComparer.OrdinalIgnoreCase);

        foreach (var file in manifest.Files)
        {
            var relativePath = NormalizeArchivePath(file.Path);
            if (!relativePath.StartsWith("payload/", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Paketmanifest enthält eine Datei außerhalb des payload-Verzeichnisses: " + file.Path);
            if (!archiveEntries.TryGetValue(relativePath, out var entry))
                throw new InvalidDataException("Paketdatei fehlt beim Entpacken: " + relativePath);

            var destination = Path.GetFullPath(Path.Combine(stageRoot, relativePath.Replace('/', Path.DirectorySeparatorChar)));
            var stagePrefix = Path.GetFullPath(stageRoot).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (!destination.StartsWith(stagePrefix, StringComparison.OrdinalIgnoreCase))
                throw new SecurityException("Paketpfad verlässt den temporären Setup-Ordner: " + relativePath);

            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            using var input = entry.Open();
            using var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            input.CopyTo(output);
        }
    }

    private static string NormalizeArchivePath(string path) => path.Replace('\\', '/').TrimStart('/');

    private static void ValidateStagedPayload(string stageRoot, PackageManifest manifest, InstallPaths paths)
    {
        foreach (var file in manifest.Files)
        {
            var relativePath = NormalizeArchivePath(file.Path);
            var stagedPath = GetStagedPayloadPath(stageRoot, relativePath);
            var info = new FileInfo(stagedPath);
            if (!info.Exists || info.Length != file.Length || info.Length == 0)
                throw new InvalidDataException("Paketdatei fehlt nach dem Entpacken oder hat eine abweichende Größe: " + relativePath);
            if (!string.Equals(ComputeSha256(stagedPath), file.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("SHA-256-Prüfung der entpackten Paketdatei fehlgeschlagen: " + relativePath);
            ValidateSupportedPayloadPath(relativePath);
            _ = GetInstalledPayloadTarget(paths, relativePath); // Reject unsupported target paths before any Emby file is changed.
        }

        var required = new[]
        {
            Path.Combine(stageRoot, "payload", "plugin", PluginFileName),
            Path.Combine(stageRoot, "payload", "plugin", ManagedSkiaFileName),
            Path.Combine(stageRoot, "payload", "native", "x64", NativeSkiaFileName),
            Path.Combine(stageRoot, "payload", "gateway", GatewayExeName),
            Path.Combine(stageRoot, "payload", "gateway", "appsettings.json")
        };
        foreach (var file in required)
        {
            var info = new FileInfo(file);
            if (!info.Exists || info.Length == 0)
                throw new InvalidDataException("Erforderliche Paketdatei fehlt nach dem Entpacken oder ist leer: " + file);
        }
        ValidateNativeX64(required[2]);
    }

    private static void ValidateSupportedPayloadPath(string relativePath)
    {
        const string pluginPrefix = "payload/plugin/";
        const string nativePrefix = "payload/native/";
        if (relativePath.StartsWith(pluginPrefix, StringComparison.OrdinalIgnoreCase))
        {
            var relative = relativePath[pluginPrefix.Length..];
            if (!string.Equals(relative, PluginFileName, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(relative, ManagedSkiaFileName, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Das Paket enthält eine nicht unterstützte zusätzliche Plugin-Datei. Der Installer würde sie nicht gezielt sichern können: " + relativePath);
        }
        else if (relativePath.StartsWith(nativePrefix, StringComparison.OrdinalIgnoreCase) &&
                 !string.Equals(relativePath, "payload/native/x64/" + NativeSkiaFileName, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("Das Paket enthält eine nicht unterstützte zusätzliche native Datei. Der Installer würde sie nicht gezielt sichern können: " + relativePath);
        }
    }

    private static void ValidateNativeX64(string path)
    {
        using var stream = File.OpenRead(path);
        using var reader = new BinaryReader(stream);
        if (reader.ReadUInt16() != 0x5A4D) throw new InvalidDataException("Native Skia-DLL besitzt keine gültige MZ-Signatur.");
        stream.Position = 0x3c;
        var peOffset = reader.ReadInt32();
        if (peOffset < 64 || peOffset > stream.Length - 6) throw new InvalidDataException("Native Skia-DLL besitzt einen ungültigen PE-Header.");
        stream.Position = peOffset;
        if (reader.ReadUInt32() != 0x00004550 || reader.ReadUInt16() != 0x8664)
            throw new InvalidDataException("Native Skia-DLL ist keine gültige Windows-x64-Datei.");
    }

    private static bool ShouldReplaceSharedDependency(string stagedPath, string destination, string displayName, Action<string> log)
    {
        if (!File.Exists(destination))
        {
            log($"{displayName} ist noch nicht vorhanden und wird installiert.");
            return true;
        }

        string stagedHash;
        string installedHash;
        try
        {
            stagedHash = ComputeSha256(stagedPath);
            installedHash = ComputeSha256(destination);
        }
        catch (IOException ex)
        {
            throw new IOException($"Die vorhandene gemeinsame Datei '{destination}' kann nicht geprüft werden, weil sie möglicherweise noch von einem anderen Prozess verwendet wird. Bitte Emby und andere Programme, die SMD-Grafikfunktionen nutzen, vollständig beenden und erneut versuchen. Es wurden noch keine Installationsdateien geändert.", ex);
        }

        if (string.Equals(stagedHash, installedHash, StringComparison.OrdinalIgnoreCase))
        {
            log($"{displayName} ist bereits byte-identisch mit dem Paket und bleibt unverändert. Eine gesperrte, aber identische Laufzeitdatei muss nicht überschrieben werden.");
            return false;
        }

        EnsureFileCanBeReplaced(destination, displayName);
        log($"{displayName} unterscheidet sich vom Paket und kann sicher aktualisiert werden.");
        return true;
    }

    private static void EnsureFileCanBeReplaced(string path, string displayName)
    {
        if (!File.Exists(path)) return;
        try
        {
            // Exclusive open is a read-only preflight. It proves that Windows currently
            // permits replacement before any plugin, port, or gateway files are changed.
            using var stream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException ex)
        {
            throw new IOException($"Die vorhandene Datei '{path}' ({displayName}) wird noch von einem anderen Prozess verwendet. Bitte beende Emby und alle weiteren Programme, die diese SMD-Laufzeit verwenden, vollständig. Es wurden noch keine Installationsdateien geändert.", ex);
        }
        catch (UnauthorizedAccessException ex)
        {
            throw new UnauthorizedAccessException($"Auf die vorhandene Datei '{path}' ({displayName}) kann nicht schreibend zugegriffen werden. Bitte Berechtigungen prüfen. Es wurden noch keine Installationsdateien geändert.", ex);
        }
    }

    private static void CopyFileFromStage(string stageRoot, string relativePath, string destination)
    {
        var source = GetStagedPayloadPath(stageRoot, relativePath);
        if (!File.Exists(source)) throw new FileNotFoundException("Stagedatei fehlt.", source);
        CopyFileAtomically(source, destination);
    }

    private static void CopyFileAtomically(string source, string destination)
    {
        var destinationDirectory = Path.GetDirectoryName(destination)!;
        Directory.CreateDirectory(destinationDirectory);
        var temporaryPath = Path.Combine(destinationDirectory, "." + Path.GetFileName(destination) + ".smd-new-" + Guid.NewGuid().ToString("N"));
        try
        {
            File.Copy(source, temporaryPath, overwrite: false);
            if (File.Exists(destination))
                File.Replace(temporaryPath, destination, destinationBackupFileName: null, ignoreMetadataErrors: true);
            else
                File.Move(temporaryPath, destination);
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                try { File.Delete(temporaryPath); }
                catch { /* Preserve the original deploy/rollback exception. */ }
            }
        }
    }

    private static void CopyDirectory(string source, string destination)
    {
        if (!Directory.Exists(source)) throw new DirectoryNotFoundException("Gateway-Paketordner fehlt: " + source);
        Directory.CreateDirectory(destination);
        foreach (var directory in Directory.GetDirectories(source, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(source, directory);
            Directory.CreateDirectory(Path.Combine(destination, relative));
        }
        foreach (var file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(source, file);
            var target = Path.Combine(destination, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, overwrite: true);
        }
    }

    private static string? BackupFileIfPresent(string path, string timestamp)
    {
        if (!File.Exists(path)) return null;
        var backup = path + ".backup-" + timestamp;
        File.Copy(path, backup, overwrite: false);
        return backup;
    }

    private static void MoveLegacyRootDependencies(string pluginDirectory, string timestamp, List<(string Original, string Backup)> moved, Action<string> log)
    {
        var names = new[] { "libSkiaSharp.dll", "libHarfBuzzSharp.dll", "ShimSkiaSharp.dll", "Svg.Skia.dll", "Svg.Custom.dll", "Svg.Model.dll" };
        foreach (var name in names)
        {
            var original = Path.Combine(pluginDirectory, name);
            if (!File.Exists(original)) continue;
            var backup = original + ".smd-legacy-" + timestamp;
            File.Move(original, backup);
            moved.Add((original, backup));
            log($"Veraltete native Plugin-Abhängigkeit wurde aus dem Emby-DLL-Scan entfernt und gesichert: {name}");
        }
    }

    private static string GetStagedPayloadPath(string stageRoot, string relativePath)
    {
        var destination = Path.GetFullPath(Path.Combine(stageRoot, relativePath.Replace('/', Path.DirectorySeparatorChar)));
        var prefix = Path.GetFullPath(stageRoot).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (!destination.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            throw new SecurityException("Paketpfad verlässt den temporären Setup-Ordner: " + relativePath);
        return destination;
    }

    private static string GetInstalledPayloadTarget(InstallPaths paths, string relativePath)
    {
        const string pluginPrefix = "payload/plugin/";
        const string nativePrefix = "payload/native/";
        const string gatewayPrefix = "payload/gateway/";
        string baseDirectory;
        string relative;
        if (relativePath.StartsWith(pluginPrefix, StringComparison.OrdinalIgnoreCase))
        {
            baseDirectory = paths.PluginDirectory;
            relative = relativePath[pluginPrefix.Length..];
        }
        else if (relativePath.StartsWith(nativePrefix, StringComparison.OrdinalIgnoreCase))
        {
            baseDirectory = paths.NativeDirectory;
            relative = relativePath[nativePrefix.Length..];
        }
        else if (relativePath.StartsWith(gatewayPrefix, StringComparison.OrdinalIgnoreCase))
        {
            baseDirectory = paths.GatewayDirectory;
            relative = relativePath[gatewayPrefix.Length..];
        }
        else
        {
            throw new InvalidDataException("Nicht unterstützter Nutzdatenbereich im SMD-Paket: " + relativePath);
        }

        var target = Path.GetFullPath(Path.Combine(baseDirectory, relative.Replace('/', Path.DirectorySeparatorChar)));
        var prefix = Path.GetFullPath(baseDirectory).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (!target.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            throw new SecurityException("Installationspfad verlässt das vorgesehene SMD-Zielverzeichnis: " + relativePath);
        return target;
    }

    private static void VerifyInstalledPayload(string stageRoot, InstallPaths paths, PackageManifest manifest)
    {
        foreach (var file in manifest.Files)
        {
            var relativePath = NormalizeArchivePath(file.Path);
            var source = GetStagedPayloadPath(stageRoot, relativePath);
            var target = GetInstalledPayloadTarget(paths, relativePath);
            if (!File.Exists(target) || new FileInfo(target).Length != file.Length)
                throw new IOException("Installationsprüfung fehlgeschlagen; Datei fehlt oder Dateigröße stimmt nicht: " + target);
            var sourceHash = ComputeSha256(source);
            var targetHash = ComputeSha256(target);
            if (!string.Equals(sourceHash, file.Sha256, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(sourceHash, targetHash, StringComparison.OrdinalIgnoreCase))
                throw new IOException("Installationsprüfung fehlgeschlagen; SHA-256 stimmt nicht mit dem geprüften Paket überein: " + target);
        }
    }

    private static string ComputeSha256(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(stream));
    }

    private static void RestoreOriginalFile(string target, bool existedBefore, string? backup)
    {
        if (existedBefore)
        {
            if (backup is null || !File.Exists(backup))
                throw new FileNotFoundException("Die vor der Änderung erwartete Rollback-Sicherung fehlt.", backup);
            CopyFileAtomically(backup, target);
        }
        else if (File.Exists(target))
        {
            File.Delete(target);
        }
    }

    private static void RemoveEmptyDirectoryChain(string startDirectory, string stopDirectory)
    {
        var current = Path.GetFullPath(startDirectory);
        var stop = Path.GetFullPath(stopDirectory);
        while (current.StartsWith(stop + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
               string.Equals(current, stop, StringComparison.OrdinalIgnoreCase))
        {
            if (!Directory.Exists(current))
            {
                if (string.Equals(current, stop, StringComparison.OrdinalIgnoreCase)) return;
            }
            else
            {
                if (Directory.EnumerateFileSystemEntries(current).Any()) return;
                Directory.Delete(current);
            }

            if (string.Equals(current, stop, StringComparison.OrdinalIgnoreCase)) return;
            var parent = Directory.GetParent(current);
            if (parent is null) return;
            current = parent.FullName;
        }
    }

    private static void TryRollback(Action action, string area, List<string> errors)
    {
        try { action(); }
        catch (Exception ex) { errors.Add(area + ": " + ex.Message); }
    }

    private static void StopOwnedGateway(InstallPaths paths, Action<string> log)
    {
        foreach (var process in Process.GetProcessesByName("SMD.SearchGateway"))
        {
            using (process)
            {
                try
                {
                    var processPath = process.MainModule?.FileName;
                    if (!string.IsNullOrWhiteSpace(processPath) &&
                        string.Equals(Path.GetFullPath(processPath), Path.GetFullPath(paths.GatewayExecutable), StringComparison.OrdinalIgnoreCase))
                    {
                        process.Kill(entireProcessTree: true);
                        process.WaitForExit(5000);
                        log("Ein noch laufender, zur vorhandenen SMD-Installation gehörender Gateway wurde beendet.");
                    }
                }
                catch (Exception ex)
                {
                    log("Hinweis: Vorhandener SMD Gateway konnte nicht automatisch beendet werden: " + ex.Message);
                }
            }
        }
    }

    private static string? MoveFileToUninstalledBackup(string path, string timestamp)
    {
        if (!File.Exists(path)) return null;
        var backup = path + ".uninstalled-" + timestamp;
        File.Move(path, backup);
        return backup;
    }

    private static string? MoveDirectoryToUninstalledBackup(string path, string timestamp)
    {
        if (!Directory.Exists(path)) return null;
        var backup = path + ".uninstalled-" + timestamp;
        Directory.Move(path, backup);
        return backup;
    }

    private static void RestoreMovedFile(string? backup)
    {
        if (backup is null || !File.Exists(backup)) return;
        var original = backup[..backup.LastIndexOf(".uninstalled-", StringComparison.OrdinalIgnoreCase)];
        File.Move(backup, original, overwrite: true);
    }

    private static void RestoreMovedDirectory(string? backup)
    {
        if (backup is null || !Directory.Exists(backup)) return;
        var original = backup[..backup.LastIndexOf(".uninstalled-", StringComparison.OrdinalIgnoreCase)];
        Directory.Move(backup, original);
    }
}
