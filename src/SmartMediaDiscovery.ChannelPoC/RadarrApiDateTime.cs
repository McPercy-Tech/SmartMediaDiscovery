using System;
using System.Globalization;

namespace SmartMediaDiscovery.ChannelPoC
{
    /// <summary>
    /// Radarr v3 returns timestamps as ISO-8601 strings. DataContractJsonSerializer
    /// expects the legacy Microsoft /Date(...)/ representation for DateTime members,
    /// so API DTOs keep these values as strings and parse them here.
    /// </summary>
    internal static class RadarrApiDateTime
    {
        public static DateTime ParseUtcOrMinValue(string value)
        {
            DateTime parsed;
            return TryParseUtc(value, out parsed) ? parsed : DateTime.MinValue;
        }

        public static DateTime? ParseNullableUtc(string value)
        {
            DateTime parsed;
            return TryParseUtc(value, out parsed) ? (DateTime?)parsed : null;
        }

        private static bool TryParseUtc(string value, out DateTime result)
        {
            result = DateTime.MinValue;
            if (string.IsNullOrWhiteSpace(value)) return false;

            var text = value.Trim();
            if (text.StartsWith("/Date(", StringComparison.Ordinal) && text.EndsWith(")/", StringComparison.Ordinal))
            {
                var millisecondsText = text.Substring(6, text.Length - 8);
                long milliseconds;
                if (long.TryParse(millisecondsText, NumberStyles.Integer, CultureInfo.InvariantCulture, out milliseconds))
                {
                    try
                    {
                        result = DateTimeOffset.FromUnixTimeMilliseconds(milliseconds).UtcDateTime;
                        return true;
                    }
                    catch (ArgumentOutOfRangeException) { return false; }
                }
                return false;
            }

            DateTimeOffset timestamp;
            if (DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out timestamp))
            {
                result = timestamp.UtcDateTime;
                return true;
            }

            return false;
        }
    }
}
