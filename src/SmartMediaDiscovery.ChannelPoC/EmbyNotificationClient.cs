using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.Serialization.Json;
using System.Text;

namespace SmartMediaDiscovery.ChannelPoC
{
    /// <summary>Sends short native Emby client messages to sessions advertising DisplayMessage.</summary>
    internal static class EmbyNotificationClient
    {
        public static void SendToConnectedClients(PluginConfiguration configuration,
            SmdNotificationRecord notification, Action<string> log, Action<string, Exception> error)
        {
            Send(configuration, notification, null, false, log, error);
        }

        public static void SendToOriginatingClient(PluginConfiguration configuration,
            SmdNotificationRecord notification, SmdNotificationOrigin origin,
            Action<string> log, Action<string, Exception> error)
        {
            // A user-initiated action must only notify its originating device. If
            // correlation is missing, omit the popup rather than broadcasting it.
            Send(configuration, notification, origin, true, log, error);
        }

        private static void Send(PluginConfiguration configuration, SmdNotificationRecord notification,
            SmdNotificationOrigin origin, bool preferOrigin, Action<string> log, Action<string, Exception> error)
        {
            if (configuration == null || notification == null ||
                !configuration.EmbyNotificationsEnabled || string.IsNullOrWhiteSpace(configuration.EmbyApiKey))
                return;

            var port = GatewayPortSettings.BackendPort;
            if (port < 1024 || port > 65535) port = 8097;
            var baseUrl = "http://127.0.0.1:" + port.ToString(System.Globalization.CultureInfo.InvariantCulture) + "/emby";
            try
            {
                var sessions = GetSessions(baseUrl, configuration.EmbyApiKey);
                var targets = sessions.Where(session => session != null && !string.IsNullOrWhiteSpace(session.Id) &&
                    session.SupportedCommands != null && session.SupportedCommands.Any(command =>
                        string.Equals(command, "DisplayMessage", StringComparison.OrdinalIgnoreCase))).ToList();

                if (preferOrigin && origin != null && !string.IsNullOrWhiteSpace(origin.DeviceId))
                {
                    targets = targets.Where(session => string.Equals(session.DeviceId, origin.DeviceId,
                        StringComparison.OrdinalIgnoreCase)).ToList();
                    if (targets.Count == 0)
                    {
                        if (log != null)
                            log("SMD-NOTIFY: Keine aktive DisplayMessage-Sitzung für Ursprungsgerät gefunden | Client=" +
                                (origin.Client ?? "unbekannt") + " | Gerät=" + (origin.DeviceName ?? origin.DeviceId));
                        return;
                    }
                }
                else if (preferOrigin)
                {
                    if (log != null)
                        log("SMD-NOTIFY: Popup ausgelassen; das Ursprungsgerät wurde nicht erfasst. Die Meldung bleibt in der SMD-Historie sichtbar.");
                    return;
                }

                foreach (var session in targets)
                {
                    try
                    {
                        var text = string.Equals(notification.Source, "Sonarr", StringComparison.OrdinalIgnoreCase)
                            ? (notification.Title ?? "Serie") + " – " + NotificationPresentation.GetPopupLabel(notification)
                            : (notification.Title ?? "Film") + " – " + (notification.Message ?? "Statusmeldung");
                        // Omitting TimeoutMs requests Emby's modal message dialog.
                        // A positive TimeoutMs is only a short toast on current clients.
                        SendMessage(baseUrl, configuration.EmbyApiKey, session.Id,
                            text, "Smart Media Discovery");
                        if (log != null)
                            log("SMD-NOTIFY: Nachricht gesendet | Client=" + (session.Client ?? "unbekannt") +
                                " | Gerät=" + (session.DeviceName ?? "unbekannt") + " | DeviceId=" +
                                (session.DeviceId ?? "unbekannt") + " | Session=" + session.Id);
                    }
                    catch (Exception ex)
                    {
                        if (error != null) error("SMD-NOTIFY: Nachricht an Client " +
                            (session.DeviceName ?? session.Id) + " fehlgeschlagen", ex);
                    }
                }
            }
            catch (Exception ex)
            {
                if (error != null) error("SMD-NOTIFY: Emby-Sitzungen konnten nicht abgefragt werden", ex);
            }
        }

        private static List<EmbySessionInfo> GetSessions(string baseUrl, string apiKey)
        {
            var request = CreateRequest(baseUrl + "/Sessions", "GET", apiKey);
            using (var response = (HttpWebResponse)request.GetResponse())
            using (var stream = response.GetResponseStream())
            {
                if (stream == null) return new List<EmbySessionInfo>();
                return new DataContractJsonSerializer(typeof(List<EmbySessionInfo>)).ReadObject(stream)
                    as List<EmbySessionInfo> ?? new List<EmbySessionInfo>();
            }
        }

        private static void SendMessage(string baseUrl, string apiKey, string sessionId,
            string message, string header)
        {
            var url = baseUrl + "/Sessions/" + Uri.EscapeDataString(sessionId) + "/Message" +
                "?Text=" + Uri.EscapeDataString(message ?? string.Empty) +
                "&Header=" + Uri.EscapeDataString(header ?? string.Empty);
            var request = CreateRequest(url, "POST", apiKey);
            request.ContentLength = 0;
            using (var response = (HttpWebResponse)request.GetResponse()) { }
        }

        private static HttpWebRequest CreateRequest(string url, string method, string apiKey)
        {
            var request = (HttpWebRequest)WebRequest.Create(url);
            request.Method = method;
            request.Accept = "application/json";
            request.UserAgent = "SmartMediaDiscovery/7";
            request.Headers["X-Emby-Token"] = apiKey.Trim();
            request.Headers["X-MediaBrowser-Token"] = apiKey.Trim();
            request.Timeout = 8000;
            request.ReadWriteTimeout = 8000;
            request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            return request;
        }
    }
}
