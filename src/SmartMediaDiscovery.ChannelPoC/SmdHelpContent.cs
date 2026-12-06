using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace SmartMediaDiscovery.ChannelPoC
{
    internal sealed class SmdHelpDocument
    {
        public SmdHelpDocument(string id, string title, string resourceName, string artworkKey)
        {
            Id = id;
            Title = title;
            ResourceName = resourceName;
            ArtworkKey = artworkKey;
        }

        public string Id { get; private set; }
        public string Title { get; private set; }
        public string ResourceName { get; private set; }
        public string ArtworkKey { get; private set; }
        public string Content { get { return SmdHelpContent.ReadAndFormat(ResourceName); } }
    }

    /// <summary>
    /// Holds the in-channel help catalogue. The Markdown files are embedded into the
    /// plugin assembly so the help remains available after the ZIP/source folder is removed.
    /// Emby channel overviews are plain text, therefore a small formatter removes Markdown
    /// syntax while preserving headings, lists, tables and links as readable text.
    /// </summary>
    internal static class SmdHelpContent
    {
        private static readonly SmdHelpDocument[] Documents =
        {
            new SmdHelpDocument("smd-help-settings-5-0-photo-v3", "Einstellungen",
                "SmartMediaDiscovery.ChannelPoC.Docs.01-Einstellungen.md", "help-settings"),
            new SmdHelpDocument("smd-help-movies-5-0-photo-v3", "Filme",
                "SmartMediaDiscovery.ChannelPoC.Docs.02-Filme.md", "help-movies"),
            new SmdHelpDocument("smd-help-series-5-0-photo-v3", "Serien",
                "SmartMediaDiscovery.ChannelPoC.Docs.03-Serien.md", "help-series"),
            new SmdHelpDocument("smd-help-music-6-0-9-photo-v4", "Musik",
                "SmartMediaDiscovery.ChannelPoC.Docs.09-Musik.md", "help-music"),
            new SmdHelpDocument("smd-help-mixed-5-0-1-photo-v2", "Filme + Serien",
                "SmartMediaDiscovery.ChannelPoC.Docs.08-Filme-Serien.md", "help-mixed"),
            new SmdHelpDocument("smd-help-global-search-5-0-photo-v3", "Globale Suche",
                "SmartMediaDiscovery.ChannelPoC.Docs.04-Globale-Suche.md", "help-global-search"),
            new SmdHelpDocument("smd-help-notifications-5-0-photo-v3", "Benachrichtigungen",
                "SmartMediaDiscovery.ChannelPoC.Docs.05-Benachrichtigungen.md", "help-notifications"),
            new SmdHelpDocument("smd-help-technical-5-0-photo-v3", "Technische Hinweise",
                "SmartMediaDiscovery.ChannelPoC.Docs.06-Technische-Hinweise.md", "help-technical"),
            new SmdHelpDocument("smd-help-sources-5-0-photo-v3", "Datenquellen",
                "SmartMediaDiscovery.ChannelPoC.Docs.07-Datenquellen.md", "help-sources")
        };

        public static IReadOnlyList<SmdHelpDocument> GetDocuments()
        {
            return Documents;
        }

        internal static string ReadAndFormat(string resourceName)
        {
            try
            {
                var assembly = typeof(SmdHelpContent).Assembly;
                using (var stream = assembly.GetManifestResourceStream(resourceName))
                {
                    if (stream == null)
                        return "Diese Anleitung ist in diesem Plugin-Paket nicht eingebunden. Bitte das vollständige SMD-Paket installieren.";

                    using (var reader = new StreamReader(stream, Encoding.UTF8, true))
                        return MarkdownToPlainText(reader.ReadToEnd());
                }
            }
            catch (Exception ex)
            {
                return "Die Anleitung konnte nicht geladen werden. Technischer Hinweis: " + ex.GetType().Name;
            }
        }

        private static string MarkdownToPlainText(string markdown)
        {
            if (string.IsNullOrWhiteSpace(markdown)) return string.Empty;

            var output = new StringBuilder(markdown.Length);
            using (var reader = new StringReader(markdown.Replace("\r\n", "\n")))
            {
                string line;
                var inCodeBlock = false;
                while ((line = reader.ReadLine()) != null)
                {
                    var value = line.TrimEnd();
                    if (value.TrimStart().StartsWith("```", StringComparison.Ordinal))
                    {
                        inCodeBlock = !inCodeBlock;
                        continue;
                    }

                    if (!inCodeBlock && value.TrimStart().StartsWith("|", StringComparison.Ordinal))
                    {
                        var table = value.Trim().Trim('|');
                        if (table.Length == 0 || IsMarkdownTableSeparator(table)) continue;
                        value = "  " + table.Replace("|", "  –  ").Trim();
                    }
                    else if (!inCodeBlock)
                    {
                        var trimmed = value.TrimStart();
                        var headingLength = 0;
                        while (headingLength < trimmed.Length && headingLength < 6 && trimmed[headingLength] == '#')
                            headingLength++;
                        if (headingLength > 0 && headingLength < trimmed.Length && trimmed[headingLength] == ' ')
                        {
                            value = "\n" + trimmed.Substring(headingLength).Trim() + "\n";
                        }
                        else if (trimmed.StartsWith("- ", StringComparison.Ordinal) || trimmed.StartsWith("* ", StringComparison.Ordinal))
                        {
                            value = "  • " + trimmed.Substring(2);
                        }
                        else if (trimmed.StartsWith("> ", StringComparison.Ordinal))
                        {
                            value = "  " + trimmed.Substring(2);
                        }
                    }

                    value = value.Replace("**", string.Empty).Replace("__", string.Empty).Replace("`", string.Empty);
                    output.AppendLine(value);
                }
            }

            return output.ToString().Trim();
        }

        private static bool IsMarkdownTableSeparator(string value)
        {
            foreach (var ch in value)
            {
                if (ch != '-' && ch != ':' && ch != '|' && ch != ' ')
                    return false;
            }
            return value.IndexOf('-') >= 0;
        }
    }
}
