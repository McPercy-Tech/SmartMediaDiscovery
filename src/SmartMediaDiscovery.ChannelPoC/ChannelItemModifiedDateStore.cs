using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using MediaBrowser.Model.Logging;

namespace SmartMediaDiscovery.ChannelPoC
{
    /// <summary>
    /// Persists the last content fingerprint and DateModified value for each SMD channel item.
    /// Emby uses a newer incoming DateModified value as a signal to enqueue a metadata refresh.
    /// Reusing the stored value for identical content prevents unchanged items from being refreshed
    /// on every Internet Channel refresh, while preserving refreshes for genuinely changed items.
    /// </summary>
    internal static class ChannelItemModifiedDateStore
    {
        private const string StoreFolderName = "smd-channel-item-modified-v1";
        private const string StoreFileHeader = "SMD-CHANNEL-ITEM-MODIFIED-V1";
        private static readonly object SyncRoot = new object();
        private static readonly Dictionary<string, StoredEntry> Cache =
            new Dictionary<string, StoredEntry>(StringComparer.OrdinalIgnoreCase);

        public static DateTimeOffset GetOrUpdate(
            string dataFolderPath,
            string itemKey,
            string fingerprint,
            ILogger logger,
            out bool changed)
        {
            changed = true;
            if (string.IsNullOrWhiteSpace(dataFolderPath) || string.IsNullOrWhiteSpace(itemKey))
                return DateTimeOffset.UtcNow;

            string rootPath;
            try
            {
                rootPath = Path.GetFullPath(Path.Combine(dataFolderPath, StoreFolderName));
            }
            catch
            {
                return DateTimeOffset.UtcNow;
            }

            var normalizedFingerprint = fingerprint ?? string.Empty;
            var cacheKey = rootPath + "|" + itemKey.Trim();

            lock (SyncRoot)
            {
                StoredEntry previous;
                if (!Cache.TryGetValue(cacheKey, out previous))
                {
                    var path = GetStoreFilePath(rootPath, itemKey);
                    previous = TryRead(path);
                    if (previous != null)
                        Cache[cacheKey] = previous;
                }

                if (previous != null &&
                    string.Equals(previous.Fingerprint, normalizedFingerprint, StringComparison.Ordinal))
                {
                    changed = false;
                    return previous.DateModifiedUtc;
                }

                var modified = DateTimeOffset.UtcNow;
                if (previous != null && modified <= previous.DateModifiedUtc)
                    modified = previous.DateModifiedUtc.AddTicks(1);

                var current = new StoredEntry(normalizedFingerprint, modified);
                Cache[cacheKey] = current;

                try
                {
                    Save(GetStoreFilePath(rootPath, itemKey), current);
                }
                catch (Exception ex)
                {
                    // Keep the in-memory value for this run. If persistence is unavailable,
                    // a later server restart may cause one additional refresh, never a skipped one.
                    if (logger != null)
                        logger.Warn("SMD-CHANNEL-ITEM-MODIFIED: Zeitstempel konnte nicht dauerhaft gespeichert werden | Grund={0}", ex.Message);
                }

                changed = true;
                return modified;
            }
        }

        private static string GetStoreFilePath(string rootPath, string itemKey)
        {
            using (var sha256 = SHA256.Create())
            {
                var bytes = Encoding.UTF8.GetBytes(itemKey ?? string.Empty);
                var hash = BitConverter.ToString(sha256.ComputeHash(bytes))
                    .Replace("-", string.Empty)
                    .ToLowerInvariant();
                return Path.Combine(rootPath, hash + ".txt");
            }
        }

        private static StoredEntry TryRead(string path)
        {
            try
            {
                if (!File.Exists(path)) return null;
                var lines = File.ReadAllLines(path, Encoding.UTF8);
                if (lines.Length < 3 ||
                    !string.Equals(lines[0].Trim(), StoreFileHeader, StringComparison.Ordinal) ||
                    string.IsNullOrWhiteSpace(lines[1]))
                    return null;

                long ticks;
                if (!long.TryParse(lines[2].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out ticks) ||
                    ticks <= 0 ||
                    ticks > DateTime.MaxValue.Ticks)
                    return null;

                return new StoredEntry(lines[1].Trim(), new DateTimeOffset(ticks, TimeSpan.Zero));
            }
            catch
            {
                // A missing or unreadable cache entry is treated as new so Emby receives
                // one safe refresh instead of silently retaining stale metadata.
                return null;
            }
        }

        private static void Save(string path, StoredEntry entry)
        {
            var directory = Path.GetDirectoryName(path);
            if (string.IsNullOrWhiteSpace(directory))
                throw new InvalidOperationException("Speicherordner für Channel-Zeitstempel fehlt.");

            Directory.CreateDirectory(directory);
            var temporaryPath = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllLines(
                    temporaryPath,
                    new[]
                    {
                        StoreFileHeader,
                        entry.Fingerprint,
                        entry.DateModifiedUtc.UtcDateTime.Ticks.ToString(CultureInfo.InvariantCulture)
                    },
                    new UTF8Encoding(false));

                if (File.Exists(path))
                {
                    try
                    {
                        File.Replace(temporaryPath, path, null);
                    }
                    catch
                    {
                        File.Delete(path);
                        File.Move(temporaryPath, path);
                    }
                }
                else
                {
                    File.Move(temporaryPath, path);
                }
            }
            finally
            {
                if (File.Exists(temporaryPath))
                    File.Delete(temporaryPath);
            }
        }

        private sealed class StoredEntry
        {
            public StoredEntry(string fingerprint, DateTimeOffset dateModifiedUtc)
            {
                Fingerprint = fingerprint ?? string.Empty;
                DateModifiedUtc = dateModifiedUtc.ToUniversalTime();
            }

            public string Fingerprint { get; }
            public DateTimeOffset DateModifiedUtc { get; }
        }
    }
}