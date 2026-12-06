using System;

namespace SmartMediaDiscovery.ChannelPoC
{
    internal static class NotificationPresentation
    {
        public static string GetStatusLabel(string status, string message)
        {
            switch ((status ?? string.Empty).Trim().ToLowerInvariant())
            {
                case "info": return "an Radarr übergeben";
                case "progress":
                    if (StartsWith(message, "Downloads laufen")) return "Downloads laufen";
                    if (StartsWith(message, "Import läuft")) return "Import läuft";
                    if (StartsWith(message, "Download wartet")) return "Download wartet";
                    if (StartsWith(message, "Import wartet")) return "Import wartet";
                    return "Release gefunden";
                case "success": return "Download importiert";
                case "danger": return "Download fehlgeschlagen";
                case "warning":
                    if ((message ?? string.Empty).StartsWith("Kein passender Release", StringComparison.OrdinalIgnoreCase))
                        return "Kein passender Release gefunden";
                    if (StartsWith(message, "Neuer Downloadversuch")) return "Neuer Downloadversuch";
                    if (StartsWith(message, "Radarr-Suchstatus nicht nachweisbar")) return "Suchstatus prüfen";
                    if (StartsWith(message, "Download beendet – Import nicht bestätigt")) return "Import fehlt";
                    if (StartsWith(message, "Download pausiert")) return "Download pausiert";
                    if (StartsWith(message, "Import blockiert")) return "Import blockiert";
                    return "Hinweis";
                default: return "Statusmeldung";
            }
        }

        public static string GetTileBadgeLabel(string status, string message)
        {
            return GetTileBadgeLabel(status, message, null);
        }

        public static string GetTileBadgeLabel(string status, string message, string source)
        {
            if (string.Equals(source, "Lidarr", StringComparison.OrdinalIgnoreCase))
            {
                switch ((status ?? string.Empty).Trim().ToLowerInvariant())
                {
                    case "info": return "Künstler hinzugefügt";
                    case "progress": return "Download läuft";
                    case "success": return "Abgeschlossen";
                    case "danger": return "Übergabe fehlgeschlagen";
                    default: return "Lidarr-Status";
                }
            }
            if (string.Equals(source, "Sonarr", StringComparison.OrdinalIgnoreCase))
            {
                switch ((status ?? string.Empty).Trim().ToLowerInvariant())
                {
                    case "info": return "An Sonarr übergeben";
                    case "progress": return GetSonarrProgressBadge(message);
                    case "success":
                        if (StartsWith(message, "Alle Episoden geladen")) return "Alle geladen";
                        if (StartsWith(message, "Suche abgeschlossen")) return "Nichts zu laden";
                        return "Abgeschlossen";
                    case "warning":
                        if (StartsWith(message, "Keine Releases gefunden")) return "Kein Release gefunden";
                        if (StartsWith(message, "Teilweise geladen")) return "Teilweise geladen";
                        if (StartsWith(message, "Ergebnis unvollständig")) return "Ergebnis prüfen";
                        if (StartsWith(message, "Serie nicht mehr in Sonarr vorhanden")) return "Nicht in Sonarr";
                        if (StartsWith(message, "Übergabe prüfen") || StartsWith(message, "Suche beendet")) return "Übergabe prüfen";
                        return "Hinweis";
                    case "danger":
                        if (StartsWith(message, "Downloadfehler")) return "Downloadfehler";
                        return "Suche fehlgeschlagen";
                    default: return "Sonarr-Status";
                }
            }

            switch ((status ?? string.Empty).Trim().ToLowerInvariant())
            {
                case "info": return "An Radarr übergeben";
                case "progress":
                    if (StartsWith(message, "Downloads laufen")) return "Downloads laufen";
                    if (StartsWith(message, "Import läuft")) return "Import läuft";
                    if (StartsWith(message, "Download wartet")) return "Download wartet";
                    if (StartsWith(message, "Import wartet")) return "Import wartet";
                    return "Release gefunden";
                case "success": return "Download importiert";
                case "danger":
                    if (StartsWith(message, "Radarr-Suche fehlgeschlagen")) return "Suche fehlgeschlagen";
                    return "Download fehlgeschlagen";
                case "warning":
                    if (StartsWith(message, "Kein passender Release")) return "Kein Release gefunden";
                    if (StartsWith(message, "Neuer Downloadversuch")) return "Neuer Versuch";
                    if (StartsWith(message, "Radarr-Suchstatus nicht nachweisbar")) return "Suchstatus prüfen";
                    if (StartsWith(message, "Download beendet – Import nicht bestätigt")) return "Import nicht bestätigt";
                    if (StartsWith(message, "Download pausiert")) return "Download pausiert";
                    if (StartsWith(message, "Import blockiert")) return "Import blockiert";
                    return "Hinweis";
                default: return "Statusmeldung";
            }
        }

        public static string GetStatusLabel(SmdNotificationRecord notification)
        {
            if (notification == null) return "Statusmeldung";
            if (string.Equals(notification.Source, "Lidarr", StringComparison.OrdinalIgnoreCase))
            {
                switch ((notification.Status ?? string.Empty).Trim().ToLowerInvariant())
                {
                    case "info": return "Künstler hinzugefügt";
                    case "progress": return "Download läuft";
                    case "success": return "Download abgeschlossen";
                    case "danger": return "Lidarr-Übergabe fehlgeschlagen";
                    default: return "Lidarr-Statusmeldung";
                }
            }
            if (string.Equals(notification.Source, "Sonarr", StringComparison.OrdinalIgnoreCase))
            {
                switch ((notification.Status ?? string.Empty).Trim().ToLowerInvariant())
                {
                    case "info": return "An Sonarr übergeben";
                    case "progress": return GetSonarrProgressDetail(notification.Message);
                    case "success":
                        if (StartsWith(notification.Message, "Alle Episoden geladen")) return "Alle Episoden geladen";
                        if (StartsWith(notification.Message, "Suche abgeschlossen")) return "Keine fehlenden Episoden";
                        return "Sonarr-Auftrag abgeschlossen";
                    case "warning":
                        if (StartsWith(notification.Message, "Keine Releases gefunden")) return "Keine Releases gefunden";
                        if (StartsWith(notification.Message, "Teilweise geladen")) return "Sonarr: teilweise geladen";
                        if (StartsWith(notification.Message, "Ergebnis unvollständig")) return "Sonarr-Ergebnis unvollständig";
                        if (StartsWith(notification.Message, "Serie nicht mehr in Sonarr vorhanden")) return "Serie nicht mehr in Sonarr vorhanden";
                        if (StartsWith(notification.Message, "Übergabe prüfen") || StartsWith(notification.Message, "Suche beendet")) return "Sonarr prüft die Downloadübergabe";
                        return "Sonarr-Hinweis";
                    case "danger":
                        if (StartsWith(notification.Message, "Downloadfehler")) return "Sonarr-Downloadfehler";
                        return "Sonarr-Suche fehlgeschlagen";
                    default: return "Sonarr-Statusmeldung";
                }
            }
            if (string.Equals(notification.Status, "danger", StringComparison.OrdinalIgnoreCase) &&
                StartsWith(notification.Message, "Radarr-Suche fehlgeschlagen")) return "Radarr-Suche fehlgeschlagen";
            if (string.Equals(notification.Status, "warning", StringComparison.OrdinalIgnoreCase) &&
                StartsWith(notification.Message, "Radarr-Suchstatus nicht nachweisbar")) return "Radarr-Suchstatus nicht nachweisbar";
            return GetStatusLabel(notification.Status, notification.Message);
        }

        public static string GetPopupLabel(SmdNotificationRecord notification)
        {
            if (notification == null) return "Statusmeldung";
            if (string.Equals(notification.Source, "Lidarr", StringComparison.OrdinalIgnoreCase))
            {
                switch ((notification.Status ?? string.Empty).Trim().ToLowerInvariant())
                {
                    case "info": return "Künstler hinzugefügt";
                    case "progress": return "Download läuft";
                    case "success": return "Download abgeschlossen";
                    case "danger": return "Übergabe fehlgeschlagen";
                    default: return "Lidarr-Status";
                }
            }
            if (!string.Equals(notification.Source, "Sonarr", StringComparison.OrdinalIgnoreCase))
                return notification.Message ?? "Statusmeldung";

            switch ((notification.Status ?? string.Empty).Trim().ToLowerInvariant())
            {
                case "info": return "an Sonarr übergeben";
                case "progress": return GetSonarrProgressBadge(notification.Message);
                case "success": return StartsWith(notification.Message, "Alle Episoden geladen") ? "alle Episoden geladen" : "abgeschlossen";
                case "warning":
                    if (StartsWith(notification.Message, "Keine Releases gefunden")) return "keine Releases gefunden";
                    if (StartsWith(notification.Message, "Teilweise geladen")) return "teilweise geladen";
                    if (StartsWith(notification.Message, "Ergebnis unvollständig")) return "Ergebnis unvollständig";
                    if (StartsWith(notification.Message, "Serie nicht mehr in Sonarr vorhanden")) return "Serie nicht mehr in Sonarr vorhanden";
                    if (StartsWith(notification.Message, "Übergabe prüfen") || StartsWith(notification.Message, "Suche beendet")) return "Übergabe prüfen";
                    return "Sonarr-Hinweis";
                case "danger":
                    if (StartsWith(notification.Message, "Downloadfehler")) return "Downloadfehler";
                    return "Suche fehlgeschlagen";
                default: return "Sonarr-Status";
            }
        }

        private static string GetSonarrProgressBadge(string message)
        {
            // Final/intermediate result phrases take precedence over the generic progress status.
            if (StartsWith(message, "Keine Releases gefunden")) return "Kein Release gefunden";
            if (StartsWith(message, "Teilweise geladen")) return "Teilweise geladen";
            if (StartsWith(message, "Downloadfehler")) return "Downloadfehler";
            if (StartsWith(message, "Ergebnis unvollständig")) return "Ergebnis prüfen";
            if (StartsWith(message, "Alle Episoden geladen")) return "Alle geladen";
            if (StartsWith(message, "Downloads und Import laufen")) return "Downloads + Import";
            if (StartsWith(message, "Downloads laufen")) return "Downloads laufen";
            if (StartsWith(message, "Import läuft")) return "Import läuft";
            if (StartsWith(message, "Downloadprüfung läuft")) return "Fehlerprüfung";
            if (StartsWith(message, "Übergabe prüfen") || StartsWith(message, "Suche beendet")) return "Übergabe prüfen";
            if (StartsWith(message, "Suche fehlgeschlagen")) return "Suche fehlgeschlagen";
            // A non-empty downstream queue is included in all current queue-phase messages.
            // Retain a safe fallback for older persisted messages that predate explicit phases.
            if (!string.IsNullOrWhiteSpace(message) && message.IndexOf("offene Vorgänge", StringComparison.OrdinalIgnoreCase) >= 0)
                return "Downloads laufen";
            return "Suche läuft";
        }

        private static string GetSonarrProgressDetail(string message)
        {
            if (StartsWith(message, "Keine Releases gefunden")) return "Keine Releases gefunden";
            if (StartsWith(message, "Downloads und Import laufen")) return "Sonarr: Downloads und Import laufen";
            if (StartsWith(message, "Downloads laufen")) return "Sonarr-Downloads laufen";
            if (StartsWith(message, "Import läuft")) return "Sonarr-Import läuft";
            if (StartsWith(message, "Downloadprüfung läuft")) return "Sonarr prüft einen Downloadfehler";
            if (StartsWith(message, "Übergabe prüfen") || StartsWith(message, "Suche beendet")) return "Sonarr prüft die Downloadübergabe";
            if (StartsWith(message, "Suche fehlgeschlagen")) return "Sonarr-Suche fehlgeschlagen";
            return GetSonarrProgressBadge(message) == "Downloads laufen" ? "Sonarr-Downloads laufen" : "Sonarr-Suche läuft";
        }

        private static bool StartsWith(string value, string prefix)
        {
            return !string.IsNullOrWhiteSpace(value) && value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
        }

        public static string GetDetailText(SmdNotificationRecord notification)
        {
            if (notification == null || string.IsNullOrWhiteSpace(notification.Message)) return null;
            var message = notification.Message.Trim();

            if (string.Equals(notification.Source, "Lidarr", StringComparison.OrdinalIgnoreCase)) return null;
            if (notification.Status == "info" && message.StartsWith("Film hinzugefügt", StringComparison.OrdinalIgnoreCase))
                return "Film hinzugefügt";
            if (notification.Status == "info" && message.StartsWith("Serie hinzugefügt", StringComparison.OrdinalIgnoreCase))
                return "Serie hinzugefügt";
            if (notification.Status == "info" && message.StartsWith("An Sonarr übergeben", StringComparison.OrdinalIgnoreCase))
                return null;

            // The status already appears on the detail page; retain only the useful release/file or error detail below it.
            var prefixes = new[]
            {
                "Release gefunden", "Downloads laufen", "Import läuft", "Download wartet", "Import wartet",
                "Import blockiert", "Download pausiert", "Download importiert", "Download fehlgeschlagen",
                "Download beendet – Import nicht bestätigt", "Radarr-Suche fehlgeschlagen",
                "Radarr-Suchstatus nicht nachweisbar",
                "Kein passender Release gefunden", "Neuer Downloadversuch"
            };
            foreach (var prefix in prefixes)
            {
                if (!message.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                var suffix = message.Length > prefix.Length
                    ? message.Substring(prefix.Length).Trim().TrimStart('–', '-', ':').Trim()
                    : string.Empty;
                if (suffix.Length == 0) return null;
                if (prefix.StartsWith("Release", StringComparison.OrdinalIgnoreCase)) return "Release: " + suffix;
                if (prefix.StartsWith("Download importiert", StringComparison.OrdinalIgnoreCase)) return "Datei: " + suffix;
                return suffix;
            }

            return message;
        }
    }
}
