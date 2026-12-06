using System;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using MediaBrowser.Model.Logging;

namespace SmartMediaDiscovery.ChannelPoC
{
    /// <summary>
    /// Shared runtime port settings written by Build-And-Install.ps1.
    /// The installer owns port selection; the plugin and artwork URL builder
    /// consume the same validated values so no component relies on stale defaults.
    /// </summary>
    internal static class GatewayPortSettings
    {
        private static readonly object Sync = new object();
        private static int _clientPort = 8096;
        private static int _backendPort = 8097;

        public static int ClientPort
        {
            get { lock (Sync) { return _clientPort; } }
        }

        public static int BackendPort
        {
            get { lock (Sync) { return _backendPort; } }
        }

        public static void Initialize(string programDataPath, PluginConfiguration configuration, ILogger logger)
        {
            var clientPort = IsValidPort(configuration == null ? 0 : configuration.SearchGatewayPort)
                ? configuration.SearchGatewayPort : 8096;
            var backendPort = IsValidPort(configuration == null ? 0 : configuration.SearchGatewayBackendPort)
                ? configuration.SearchGatewayBackendPort : 8097;

            var settingsPath = Path.Combine(programDataPath, "SmartMediaDiscovery", "gateway-ports.json");
            if (File.Exists(settingsPath))
            {
                var json = File.ReadAllText(settingsPath);
                clientPort = ReadPort(json, "ClientPort");
                backendPort = ReadPort(json, "BackendPort");
            }
            else if (logger != null)
            {
                logger.Info("SMD-GATEWAY-PORTS: gateway-ports.json fehlt; verwende die gespeicherten Plugin-Standardwerte. Erwarteter Pfad={0}", settingsPath);
            }

            ValidatePair(clientPort, backendPort);
            lock (Sync)
            {
                _clientPort = clientPort;
                _backendPort = backendPort;
            }

            if (logger != null)
                logger.Info("SMD-GATEWAY-PORTS: Portkonfiguration geladen | ClientPort={0} | BackendPort={1} | Quelle={2}",
                    clientPort, backendPort, File.Exists(settingsPath) ? settingsPath : "Plugin-Konfiguration");
        }

        private static int ReadPort(string json, string propertyName)
        {
            if (string.IsNullOrWhiteSpace(json))
                throw new InvalidDataException("Die SMD-Gateway-Portdatei ist leer.");

            var pattern = "\"" + Regex.Escape(propertyName) + "\"\\s*:\\s*(\\d+)";
            var match = Regex.Match(json, pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            int value;
            if (!match.Success || !int.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out value))
                throw new InvalidDataException("Die SMD-Gateway-Portdatei enthält keinen gültigen Wert für " + propertyName + ".");
            return value;
        }

        private static void ValidatePair(int clientPort, int backendPort)
        {
            if (!IsValidPort(clientPort) || !IsValidPort(backendPort))
                throw new InvalidDataException("SMD-Gateway-Ports müssen zwischen 1024 und 65535 liegen.");
            if (clientPort == backendPort)
                throw new InvalidDataException("SMD-Gateway-Client-Port und internes Emby-Backend dürfen nicht identisch sein.");
        }

        private static bool IsValidPort(int port)
        {
            return port >= 1024 && port <= 65535;
        }
    }
}
