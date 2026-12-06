using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;

namespace SmartMediaDiscovery.ChannelPoC
{
    /// <summary>
    /// Short-lived correlation between the authenticated FavoriteItems request
    /// seen by the Gateway and Emby's subsequent UserDataSaved event.
    /// </summary>
    internal static class NotificationOriginStore
    {
        private sealed class Entry
        {
            public string DeviceId;
            public string Client;
            public string DeviceName;
            public DateTime RecordedUtc;
        }

        private static readonly ConcurrentDictionary<string, Entry> Entries =
            new ConcurrentDictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
        private static readonly TimeSpan MaximumAge = TimeSpan.FromSeconds(30);

        public static void Record(Guid userId, long itemId, string deviceId, string client, string deviceName)
        {
            if (userId == Guid.Empty || itemId <= 0 || string.IsNullOrWhiteSpace(deviceId))
                return;

            PruneExpiredEntries();
            Entries[CreateKey(userId, itemId)] = new Entry
            {
                DeviceId = deviceId.Trim(),
                Client = string.IsNullOrWhiteSpace(client) ? null : client.Trim(),
                DeviceName = string.IsNullOrWhiteSpace(deviceName) ? null : deviceName.Trim(),
                RecordedUtc = DateTime.UtcNow
            };
        }

        public static bool TryTake(Guid userId, long itemId, out SmdNotificationOrigin origin)
        {
            origin = null;
            if (userId == Guid.Empty || itemId <= 0)
                return false;

            Entry entry;
            if (!Entries.TryRemove(CreateKey(userId, itemId), out entry) || entry == null)
                return false;

            var age = DateTime.UtcNow - entry.RecordedUtc;
            if (age < TimeSpan.Zero || age > MaximumAge)
                return false;

            origin = new SmdNotificationOrigin
            {
                DeviceId = entry.DeviceId,
                Client = entry.Client,
                DeviceName = entry.DeviceName
            };
            return !string.IsNullOrWhiteSpace(origin.DeviceId);
        }

        private static void PruneExpiredEntries()
        {
            var cutoff = DateTime.UtcNow - MaximumAge;
            foreach (var pair in Entries)
            {
                if (pair.Value == null || pair.Value.RecordedUtc < cutoff)
                {
                    ((ICollection<KeyValuePair<string, Entry>>)Entries).Remove(pair);
                }
            }
        }

        private static string CreateKey(Guid userId, long itemId)
        {
            return userId.ToString("N") + ":" + itemId.ToString(CultureInfo.InvariantCulture);
        }
    }

    internal sealed class SmdNotificationOrigin
    {
        public string DeviceId { get; set; }
        public string Client { get; set; }
        public string DeviceName { get; set; }
    }
}
