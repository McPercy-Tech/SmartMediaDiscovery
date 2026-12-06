using System.Diagnostics;
using System.Runtime.InteropServices;

namespace SMD.Setup;

internal static class FirewallManager
{
    private const int TcpProtocol = 6;
    private const int InboundDirection = 1;
    private const int AllowAction = 1;
    private const int BlockAction = 0;
    private const int AllProfiles = 0x7fffffff;
    private const string LegacyRuleName = "SMDSearchGateway18096";

    public static void Apply(int clientPort, int backendPort, Action<string> log)
    {
        ValidatePorts(clientPort, backendPort);
        log($"Windows-Firewall: TCP {clientPort} erlauben und TCP {backendPort} eingehend sperren …");
        RunElevated("apply", clientPort, backendPort);
        log("Windows-Firewallregeln wurden durch Windows bestätigt.");
    }

    public static void Remove(int clientPort, int backendPort, Action<string> log)
    {
        ValidatePorts(clientPort, backendPort);
        log("SMD-Firewallregeln werden entfernt …");
        RunElevated("remove", clientPort, backendPort);
        log("SMD-Firewallregeln wurden entfernt.");
    }

    public static int RunPrivilegedCommand(string[] args)
    {
        if (args.Length != 4 || !string.Equals(args[0], "--firewall", StringComparison.OrdinalIgnoreCase))
            return 64;

        if (!int.TryParse(args[2], out var clientPort) || !int.TryParse(args[3], out var backendPort))
            return 65;

        try
        {
            ValidatePorts(clientPort, backendPort);
            var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
            var principal = new System.Security.Principal.WindowsPrincipal(identity);
            if (!principal.IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator))
                return 66;

            var action = args[1].ToLowerInvariant();
            return action switch
            {
                "apply" => ApplyRulesPrivileged(clientPort, backendPort),
                "remove" => RemoveRulesPrivileged(clientPort, backendPort),
                _ => 67
            };
        }
        catch (Exception ex)
        {
            try
            {
                MessageBox.Show(
                    "Die Windows-Firewall konnte nicht geändert werden.\r\n\r\n" + ex.Message,
                    "Smart Media Discovery – Firewall",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
            catch { }
            return 1;
        }
    }

    private static void RunElevated(string action, int clientPort, int backendPort)
    {
        var executable = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(executable))
            executable = Process.GetCurrentProcess().MainModule?.FileName;
        if (string.IsNullOrWhiteSpace(executable) || !File.Exists(executable))
            throw new InvalidOperationException("Der Pfad der laufenden SMD-Setup-Anwendung konnte nicht ermittelt werden.");

        var startInfo = new ProcessStartInfo
        {
            FileName = executable,
            Arguments = $"--firewall {action} {clientPort} {backendPort}",
            UseShellExecute = true,
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Hidden
        };

        try
        {
            using var process = Process.Start(startInfo)
                ?? throw new InvalidOperationException("Der erhöhte Firewall-Helfer konnte nicht gestartet werden.");
            process.WaitForExit();
            if (process.ExitCode != 0)
            {
                var description = process.ExitCode switch
                {
                    1223 => "Die Administratorbestätigung wurde abgebrochen.",
                    66 => "Der Firewall-Helfer wurde nicht mit Administratorrechten gestartet.",
                    _ => $"Windows hat die Firewalländerung mit Fehlercode {process.ExitCode} beendet."
                };
                throw new InvalidOperationException(description);
            }
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            throw new InvalidOperationException("Die UAC-Abfrage wurde abgebrochen. Die Firewall wurde nicht geändert.", ex);
        }
    }

    private static int ApplyRulesPrivileged(int clientPort, int backendPort)
    {
        object? policyObject = null;
        try
        {
            policyObject = CreateComObject("HNetCfg.FwPolicy2");
            dynamic policy = policyObject;
            dynamic rules = policy.Rules;

            var allowName = "SMDSearchGateway" + clientPort;
            var blockName = "SMDSearchGatewayBackend" + backendPort;
            var oldAllow = CaptureRule(rules, allowName);
            var oldBlock = CaptureRule(rules, blockName);
            var legacy = CaptureRule(rules, LegacyRuleName);

            try
            {
                RemoveRuleIfPresent(rules, allowName);
                RemoveRuleIfPresent(rules, blockName);
                AddRule(rules, allowName,
                    $"Smart Media Discovery – Clientzugang TCP {clientPort} (LAN + Remote)",
                    clientPort, AllowAction, "Eingehende Emby- und SMD-Clientverbindungen über den SMD Gateway zulassen.");
                AddRule(rules, blockName,
                    $"Smart Media Discovery – internes Backend TCP {backendPort} (Direktzugriff sperren)",
                    backendPort, BlockAction, "Direkte eingehende Verbindungen zum internen Emby-Backend blockieren.");

                if (!VerifyRule(rules, allowName, clientPort, AllowAction) ||
                    !VerifyRule(rules, blockName, backendPort, BlockAction))
                    throw new InvalidOperationException("Die neu angelegten Firewallregeln haben die anschließende Prüfung nicht bestanden.");

                RemoveRuleIfPresent(rules, LegacyRuleName);
                return 0;
            }
            catch
            {
                RemoveRuleIfPresent(rules, allowName);
                RemoveRuleIfPresent(rules, blockName);
                RestoreRule(rules, oldAllow);
                RestoreRule(rules, oldBlock);
                RestoreRule(rules, legacy);
                throw;
            }
        }
        finally
        {
            if (policyObject is not null && Marshal.IsComObject(policyObject))
                Marshal.FinalReleaseComObject(policyObject);
        }
    }

    private static int RemoveRulesPrivileged(int clientPort, int backendPort)
    {
        object? policyObject = null;
        try
        {
            policyObject = CreateComObject("HNetCfg.FwPolicy2");
            dynamic policy = policyObject;
            dynamic rules = policy.Rules;
            var ruleNames = new[]
            {
                "SMDSearchGateway" + clientPort,
                "SMDSearchGatewayBackend" + backendPort,
                LegacyRuleName
            };
            var snapshots = ruleNames.Select(name => CaptureRule(rules, name)).Where(snapshot => snapshot is not null).Cast<FirewallRuleSnapshot>().ToArray();
            try
            {
                foreach (var name in ruleNames) RemoveRuleIfPresent(rules, name);
                foreach (var name in ruleNames)
                {
                    if (CaptureRule(rules, name) is not null)
                        throw new InvalidOperationException("Firewallregel konnte nicht vollständig entfernt werden: " + name);
                }
                return 0;
            }
            catch (Exception removeException)
            {
                var restoreErrors = new List<string>();
                foreach (var snapshot in snapshots)
                {
                    try
                    {
                        if (CaptureRule(rules, snapshot.Name) is null)
                            RestoreRule(rules, snapshot);
                    }
                    catch (Exception restoreException)
                    {
                        restoreErrors.Add(snapshot.Name + ": " + restoreException.Message);
                    }
                }
                var suffix = restoreErrors.Count == 0
                    ? " Die vorherigen Firewallregeln wurden wiederhergestellt."
                    : " Beim Wiederherstellen gab es Zusatzfehler: " + string.Join("; ", restoreErrors);
                throw new InvalidOperationException("Die SMD-Firewallregeln konnten nicht vollständig entfernt werden." + suffix + " Ursache: " + removeException.Message, removeException);
            }
        }
        finally
        {
            if (policyObject is not null && Marshal.IsComObject(policyObject))
                Marshal.FinalReleaseComObject(policyObject);
        }
    }

    private static object CreateComObject(string programmaticId)
    {
        var type = Type.GetTypeFromProgID(programmaticId, throwOnError: true)
            ?? throw new InvalidOperationException($"Windows-Firewall-Komponente {programmaticId} ist nicht verfügbar.");
        return Activator.CreateInstance(type)
            ?? throw new InvalidOperationException($"Windows-Firewall-Komponente {programmaticId} konnte nicht erstellt werden.");
    }

    private static void AddRule(dynamic rules, string name, string displayName, int port, int action, string description)
    {
        object ruleObject = CreateComObject("HNetCfg.FWRule");
        try
        {
            dynamic rule = ruleObject;
            rule.Name = name;
            rule.Description = displayName + ". " + description;
            rule.Protocol = TcpProtocol;
            rule.LocalPorts = port.ToString(System.Globalization.CultureInfo.InvariantCulture);
            rule.RemotePorts = "*";
            rule.LocalAddresses = "*";
            rule.RemoteAddresses = "*";
            rule.Direction = InboundDirection;
            rule.Action = action;
            rule.Enabled = true;
            rule.Profiles = AllProfiles;
            rule.InterfaceTypes = "All";
            rule.Grouping = "Smart Media Discovery";
            rule.EdgeTraversal = false;
            rules.Add(ruleObject);
        }
        finally
        {
            if (Marshal.IsComObject(ruleObject)) Marshal.FinalReleaseComObject(ruleObject);
        }
    }

    private static bool VerifyRule(dynamic rules, string name, int port, int action)
    {
        object? ruleObject = null;
        try
        {
            ruleObject = rules.Item(name);
            dynamic rule = ruleObject;
            return Convert.ToBoolean(rule.Enabled) &&
                   Convert.ToInt32(rule.Protocol) == TcpProtocol &&
                   Convert.ToInt32(rule.Direction) == InboundDirection &&
                   Convert.ToInt32(rule.Action) == action &&
                   string.Equals(Convert.ToString(rule.LocalPorts), port.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal) &&
                   Convert.ToInt32(rule.Profiles) == AllProfiles &&
                   string.Equals(Convert.ToString(rule.LocalAddresses), "*", StringComparison.Ordinal) &&
                   string.Equals(Convert.ToString(rule.RemoteAddresses), "*", StringComparison.Ordinal);
        }
        catch
        {
            return false;
        }
        finally
        {
            if (ruleObject is not null && Marshal.IsComObject(ruleObject)) Marshal.FinalReleaseComObject(ruleObject);
        }
    }

    private static FirewallRuleSnapshot? CaptureRule(dynamic rules, string name)
    {
        object? ruleObject = null;
        try
        {
            ruleObject = rules.Item(name);
            dynamic rule = ruleObject;
            return new FirewallRuleSnapshot(
                name,
                Convert.ToString(rule.Description) ?? string.Empty,
                Convert.ToInt32(rule.Protocol),
                Convert.ToString(rule.LocalPorts) ?? string.Empty,
                Convert.ToString(rule.RemotePorts) ?? "*",
                Convert.ToString(rule.LocalAddresses) ?? "Any",
                Convert.ToString(rule.RemoteAddresses) ?? "Any",
                Convert.ToInt32(rule.Direction),
                Convert.ToInt32(rule.Action),
                Convert.ToBoolean(rule.Enabled),
                Convert.ToInt32(rule.Profiles),
                Convert.ToString(rule.InterfaceTypes) ?? "All",
                Convert.ToString(rule.Grouping) ?? "Smart Media Discovery",
                Convert.ToBoolean(rule.EdgeTraversal));
        }
        catch (COMException ex) when (ex.ErrorCode == unchecked((int)0x80070002) || ex.ErrorCode == unchecked((int)0x80020009))
        {
            return null;
        }
        catch (Exception ex) when (ex.HResult == unchecked((int)0x80070002) || ex.HResult == unchecked((int)0x80020009))
        {
            return null;
        }
        finally
        {
            if (ruleObject is not null && Marshal.IsComObject(ruleObject)) Marshal.FinalReleaseComObject(ruleObject);
        }
    }

    private static void RestoreRule(dynamic rules, FirewallRuleSnapshot? snapshot)
    {
        if (snapshot is null) return;
        object ruleObject = CreateComObject("HNetCfg.FWRule");
        try
        {
            dynamic rule = ruleObject;
            rule.Name = snapshot.Name;
            rule.Description = snapshot.Description;
            rule.Protocol = snapshot.Protocol;
            rule.LocalPorts = snapshot.LocalPorts;
            rule.RemotePorts = snapshot.RemotePorts;
            rule.LocalAddresses = snapshot.LocalAddresses;
            rule.RemoteAddresses = snapshot.RemoteAddresses;
            rule.Direction = snapshot.Direction;
            rule.Action = snapshot.Action;
            rule.Enabled = snapshot.Enabled;
            rule.Profiles = snapshot.Profiles;
            rule.InterfaceTypes = snapshot.InterfaceTypes;
            rule.Grouping = snapshot.Grouping;
            rule.EdgeTraversal = snapshot.EdgeTraversal;
            rules.Add(ruleObject);
        }
        finally
        {
            if (Marshal.IsComObject(ruleObject)) Marshal.FinalReleaseComObject(ruleObject);
        }
    }

    private static void RemoveRuleIfPresent(dynamic rules, string name)
    {
        try { rules.Remove(name); }
        catch (COMException ex) when (ex.ErrorCode == unchecked((int)0x80070002) || ex.ErrorCode == unchecked((int)0x80020009)) { }
        catch (Exception ex) when (ex.HResult == unchecked((int)0x80070002) || ex.HResult == unchecked((int)0x80020009)) { }
    }

    private static void ValidatePorts(int clientPort, int backendPort)
    {
        if (clientPort is < 1024 or > 65535 || backendPort is < 1024 or > 65535 || clientPort == backendPort)
            throw new ArgumentOutOfRangeException(nameof(clientPort), "Gateway-Client-Port und internes Backend müssen gültige, unterschiedliche TCP-Ports sein.");
    }

    private sealed record FirewallRuleSnapshot(
        string Name,
        string Description,
        int Protocol,
        string LocalPorts,
        string RemotePorts,
        string LocalAddresses,
        string RemoteAddresses,
        int Direction,
        int Action,
        bool Enabled,
        int Profiles,
        string InterfaceTypes,
        string Grouping,
        bool EdgeTraversal);
}
