using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller.Plugins;
using MediaBrowser.Model.Logging;

namespace SmartMediaDiscovery.ChannelPoC
{
    /// <summary>
    /// Owns the SMD Search Gateway companion process for the lifetime of Emby.
    /// The Gateway is shipped with SMD but runs out-of-process so YARP / ASP.NET
    /// Core dependencies never enter Emby's plugin load context.
    /// </summary>
    public sealed class SearchGatewayProcessManager : IServerEntryPoint
    {
        private readonly IApplicationPaths _applicationPaths;
        private readonly ILogger _logger;
        private readonly object _sync = new object();
        private Process _process;
        private string _gatewayDirectory;
        private string _pidFile;
        private bool _stopping;

        public SearchGatewayProcessManager(IApplicationPaths applicationPaths, ILogManager logManager)
        {
            _applicationPaths = applicationPaths ?? throw new ArgumentNullException(nameof(applicationPaths));
            _logger = (logManager ?? throw new ArgumentNullException(nameof(logManager)))
                .GetLogger("SmartMediaDiscovery.ChannelPoC");
        }

        public void Run()
        {
            try
            {
                InitializePaths();
                var configuration = Plugin.Instance == null ? null : Plugin.Instance.Configuration;
                var expectedExecutable = Path.Combine(_gatewayDirectory, "SMD.SearchGateway.exe");

                // The Gateway is mandatory for the global-search path. Port values
                // are loaded from the installer-owned file before either the process
                // or artwork URLs use them.
                if (configuration == null)
                    throw new InvalidOperationException("SMD-Konfiguration ist beim Serverstart nicht verfügbar.");

                GatewayPortSettings.Initialize(_applicationPaths.ProgramDataPath, configuration, _logger);
                StartGateway(configuration);
            }
            catch (Exception ex)
            {
                // A Gateway failure must never prevent Emby or the established SMD
                // channel functionality from starting.
                _logger.ErrorException("SMD-GATEWAY-PROCESS: Gateway konnte nicht gestartet werden. Emby und SMD-Channels bleiben verfügbar.", ex);
            }
        }

        private void InitializePaths()
        {
            var programData = _applicationPaths.ProgramDataPath;
            if (string.IsNullOrWhiteSpace(programData))
                throw new InvalidOperationException("Emby ProgramDataPath ist leer.");

            _gatewayDirectory = Path.Combine(programData, "SmartMediaDiscovery", "SearchGateway");
            _pidFile = Path.Combine(_gatewayDirectory, "gateway.pid");
        }

        private void StartGateway(PluginConfiguration configuration)
        {
            var executable = Path.Combine(_gatewayDirectory, "SMD.SearchGateway.exe");

            if (!File.Exists(executable))
                throw new FileNotFoundException("SMD Search Gateway fehlt. Bitte das vollständige SMD-Paket mit Build-And-Install.ps1 installieren.", executable);

            var listenPort = GatewayPortSettings.ClientPort;
            var backendPort = GatewayPortSettings.BackendPort;
            // Keep the optimized product-wide debounce value unchanged.
            const int debounce = 500;

            if (listenPort == backendPort)
                throw new InvalidOperationException("Gateway-Port und interner Emby-Port dürfen nicht identisch sein.");

            lock (_sync)
            {
                _stopping = false;
                StopStaleManagedProcess(executable);

                var startInfo = new ProcessStartInfo
                {
                    FileName = executable,
                    WorkingDirectory = _gatewayDirectory,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    Arguments =
                        "--Urls=http://*:" + listenPort +
                        " --ReverseProxy:Clusters:emby:Destinations:emby-local:Address=http://127.0.0.1:" + backendPort + "/" +
                        " --SmdGateway:DebounceMilliseconds=" + debounce +
                        " --SmdGateway:DuplicateWindowSeconds=5" +
                        " --SmdGateway:ClientHttpPort=" + listenPort +
                        " --SmdGateway:BackendHttpPort=" + backendPort
                };

                _process = new Process { StartInfo = startInfo, EnableRaisingEvents = true };
                _process.OutputDataReceived += OnGatewayOutput;
                _process.ErrorDataReceived += OnGatewayError;
                _process.Exited += OnGatewayExited;

                if (!_process.Start())
                    throw new InvalidOperationException("Process.Start hat false zurückgegeben.");

                _process.BeginOutputReadLine();
                _process.BeginErrorReadLine();
                try { File.WriteAllText(_pidFile, _process.Id.ToString()); }
                catch (Exception ex) { _logger.ErrorException("SMD-GATEWAY-PROCESS: PID-Datei konnte nicht geschrieben werden.", ex); }

                _logger.Info(
                    "SMD-GATEWAY-PROCESS: Gateway gestartet | PID={0} | Version=0.9.0 | ClientPort={1} | EmbyBackendPort={2} | DebounceMs={3} | Pfad={4}",
                    _process.Id, listenPort, backendPort, debounce, executable);
            }

            VerifyGatewayReady(listenPort);
        }

        private void StopStaleManagedProcess(string expectedExecutable)
        {
            if (string.IsNullOrWhiteSpace(_pidFile) || !File.Exists(_pidFile)) return;

            try
            {
                int pid;
                if (!int.TryParse(File.ReadAllText(_pidFile).Trim(), out pid) || pid <= 0)
                {
                    File.Delete(_pidFile);
                    return;
                }

                using (var existing = Process.GetProcessById(pid))
                {
                    string actualExecutable = null;
                    try { actualExecutable = existing.MainModule == null ? null : existing.MainModule.FileName; }
                    catch { }

                    if (!string.IsNullOrWhiteSpace(actualExecutable) &&
                        string.Equals(Path.GetFullPath(actualExecutable), Path.GetFullPath(expectedExecutable), StringComparison.OrdinalIgnoreCase))
                    {
                        _logger.Info("SMD-GATEWAY-PROCESS: Verwaisten vorherigen Gateway-Prozess beenden | PID={0}", pid);
                        existing.Kill();
                        existing.WaitForExit(5000);
                    }
                }
            }
            catch (ArgumentException)
            {
                // PID no longer exists.
            }
            catch (Exception ex)
            {
                _logger.ErrorException("SMD-GATEWAY-PROCESS: Vorheriger Gateway-Prozess konnte nicht geprüft/beendet werden.", ex);
            }
            finally
            {
                try { File.Delete(_pidFile); } catch { }
            }
        }

        private void VerifyGatewayReady(int port)
        {
            Task.Run(async () =>
            {
                var healthUrl = "http://127.0.0.1:" + port + "/__smdgateway/health";
                for (var attempt = 0; attempt < 20; attempt++)
                {
                    if (_stopping) return;
                    try
                    {
                        var request = WebRequest.Create(healthUrl);
                        request.Timeout = 1000;
                        using (var response = request.GetResponse())
                        using (var stream = response.GetResponseStream())
                        {
                            _logger.Info("SMD-GATEWAY-PROCESS: Health-Prüfung erfolgreich | URL={0}", healthUrl);
                            return;
                        }
                    }
                    catch
                    {
                        await Task.Delay(500).ConfigureAwait(false);
                    }
                }

                if (!_stopping)
                    _logger.ErrorException("SMD-GATEWAY-PROCESS: Gateway wurde gestartet, antwortet aber nicht auf die Health-Prüfung | URL=" + healthUrl,
                    new InvalidOperationException("Health-Prüfung nach 10 Sekunden nicht erfolgreich."));
            });
        }

        private void OnGatewayOutput(object sender, DataReceivedEventArgs e)
        {
            if (!string.IsNullOrWhiteSpace(e.Data))
                _logger.Info("SMD-GATEWAY: " + SanitizeLogLine(e.Data));
        }

        private void OnGatewayError(object sender, DataReceivedEventArgs e)
        {
            if (!string.IsNullOrWhiteSpace(e.Data))
                _logger.Info("SMD-GATEWAY STDERR: " + SanitizeLogLine(e.Data));
        }

        private void OnGatewayExited(object sender, EventArgs e)
        {
            try
            {
                var process = sender as Process;
                if (process != null && !_stopping)
                    _logger.ErrorException("SMD-GATEWAY-PROCESS: Gateway-Prozess wurde unerwartet beendet | ExitCode=" + process.ExitCode,
                        new InvalidOperationException("Der SMD Search Gateway wurde unerwartet beendet."));
            }
            catch { }

            try { if (!string.IsNullOrWhiteSpace(_pidFile)) File.Delete(_pidFile); } catch { }
        }

        private static string SanitizeLogLine(string value)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;
            var safe = Regex.Replace(value, "(?i)(X-Emby-Token=)[^&\\s]+", "$1[redacted]");
            safe = Regex.Replace(safe, "(?i)(X-MediaBrowser-Token=)[^&\\s]+", "$1[redacted]");
            safe = Regex.Replace(safe, "(?i)(api_key=)[^&\\s]+", "$1[redacted]");
            return safe;
        }

        public void Dispose()
        {
            lock (_sync)
            {
                _stopping = true;
                if (_process != null)
                {
                    try
                    {
                        if (!_process.HasExited)
                        {
                            _logger.Info("SMD-GATEWAY-PROCESS: Gateway wird beim Beenden von Emby gestoppt | PID={0}", _process.Id);
                            _process.Kill();
                            _process.WaitForExit(5000);
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger.ErrorException("SMD-GATEWAY-PROCESS: Gateway konnte beim Beenden nicht sauber gestoppt werden.", ex);
                    }
                    finally
                    {
                        try { _process.Dispose(); } catch { }
                        _process = null;
                    }
                }

                try { if (!string.IsNullOrWhiteSpace(_pidFile)) File.Delete(_pidFile); } catch { }
            }
        }
    }
}
