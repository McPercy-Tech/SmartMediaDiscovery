using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using MediaBrowser.Controller.Channels;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Logging;

namespace SmartMediaDiscovery.ChannelPoC
{
    /// <summary>Refreshes SMD notifications and removes obsolete SMD-owned channel records.
    /// Deletion is local to Emby's channel database; Radarr/Sonarr items are never touched.</summary>
    internal static class NotificationChannelRefresher
    {
        private static readonly object ReconcileLock = new object();

        public static void Refresh(IChannelManager channelManager, ILibraryManager libraryManager,
            ILogger logger, string reason)
        {
            if (channelManager == null)
            {
                if (logger != null)
                    logger.Warn("SMD-NOTIFY-CHANNEL: Refresh übersprungen | IChannelManager fehlt | Anlass=" + (reason ?? "unbekannt"));
                return;
            }

            try
            {
                ChannelRefreshCoordinator.RefreshAsync(
                    channelManager,
                    SmartMediaDiscoveryChannel.NotificationsRootFolderId,
                    "NOTIFY",
                    logger).GetAwaiter().GetResult();

                ReconcileCachedItems(libraryManager, logger, reason);
            }
            catch (Exception ex)
            {
                // Persistence is authoritative. A channel refresh failure must never undo a notification.
                if (logger != null)
                    logger.ErrorException("SMD-NOTIFY-CHANNEL: Benachrichtigungsordner konnte nicht aktualisiert werden | Anlass=" + (reason ?? "unbekannt"), ex);
            }
        }

        /// <summary>One-time/startup and post-refresh cleanup. Legacy 4.1.6 items have no
        /// SmdNotificationId and are deliberately removed so Emby rebuilds them with the
        /// revision-specific identity. Current records are retained only on exact ID+revision.</summary>
        public static void ReconcileCachedItems(ILibraryManager libraryManager, ILogger logger, string reason)
        {
            if (libraryManager == null)
            {
                if (logger != null) logger.Warn("SMD-NOTIFY-CLEANUP: Bereinigung übersprungen | ILibraryManager fehlt");
                return;
            }

            lock (ReconcileLock)
            {
                try
                {
                    var retained = NotificationStore.GetRecentNotifications();
                    var currentRevisions = new HashSet<string>(
                        retained.Where(x => x != null && !string.IsNullOrWhiteSpace(x.Id))
                            .Select(x => x.Id + "|" + x.CreatedUtc.Ticks.ToString(CultureInfo.InvariantCulture)),
                        StringComparer.OrdinalIgnoreCase);

                    var cachedItems = libraryManager.GetItemList(new InternalItemsQuery
                    {
                        Recursive = true,
                        AnyProviderIdEquals = new List<KeyValuePair<string, string>>
                        {
                            new KeyValuePair<string, string>("SmdNotificationEvent", "1")
                        }
                    }) ?? Array.Empty<BaseItem>();

                    var removed = 0;
                    var kept = 0;
                    foreach (var item in cachedItems)
                    {
                        if (item == null || item.ProviderIds == null) continue;

                        string eventMarker;
                        if (!item.ProviderIds.TryGetValue("SmdNotificationEvent", out eventMarker) || eventMarker != "1")
                            continue;

                        string notificationId;
                        string revision;
                        item.ProviderIds.TryGetValue("SmdNotificationId", out notificationId);
                        item.ProviderIds.TryGetValue("SmdNotificationRevision", out revision);

                        var key = string.IsNullOrWhiteSpace(notificationId) || string.IsNullOrWhiteSpace(revision)
                            ? null
                            : notificationId + "|" + revision;
                        if (key != null && currentRevisions.Contains(key))
                        {
                            kept++;
                            continue;
                        }

                        try
                        {
                            // DeleteFromExternalProvider=false is essential: these are SMD's
                            // local Emby cache objects, not records to delete from Sonarr/Radarr.
                            libraryManager.DeleteItem(item, new DeleteOptions
                            {
                                DeleteFileLocation = false,
                                DeleteFromExternalProvider = false
                            }, true);
                            removed++;
                        }
                        catch (Exception ex)
                        {
                            if (logger != null)
                                logger.ErrorException("SMD-NOTIFY-CLEANUP: Veralteter Channel-Eintrag konnte nicht entfernt werden | Titel=" +
                                    (item.Name ?? "(ohne Titel)") + " | ItemId=" + item.Id, ex);
                        }
                    }

                    if (logger != null)
                        logger.Info("SMD-NOTIFY-CLEANUP: Emby-Channel-Cache abgeglichen | Aufbewahrt={0} | Entfernt={1} | AktuelleHistorie={2} | Anlass={3}",
                            kept, removed, retained.Count, reason ?? "unbekannt");
                }
                catch (Exception ex)
                {
                    if (logger != null)
                        logger.ErrorException("SMD-NOTIFY-CLEANUP: Abgleich der alten Benachrichtigungseinträge fehlgeschlagen | Anlass=" +
                            (reason ?? "unbekannt"), ex);
                }
            }
        }
    }
}
