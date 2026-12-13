using System;
using System.Collections.Generic;
using System.Net;
using System.Threading;

namespace SmartMediaDiscovery.ChannelPoC
{
    internal sealed class MDBListPage<T>
    {
        public IList<T> Items { get; set; }
        public int FetchedItemCount { get; set; }
        public bool? HasMore { get; set; }
        public string Diagnostic { get; set; }
    }

    internal sealed class MDBListAggregationResult<T>
    {
        public List<T> Items { get; set; }
        public int ApiPages { get; set; }
        public int DuplicateCount { get; set; }
        public string PageDiagnostics { get; set; }
    }

    /// <summary>
    /// Aggregates every MDBList list-items response before Emby receives the channel result.
    /// The API allows up to 1,000 records per response; this is a per-request limit only.
    /// </summary>
    internal static class MDBListPagination
    {
        internal const int ApiPageSize = 1000;

        internal static bool? ReadHasMoreHeader(HttpWebResponse response)
        {
            if (response == null) throw new ArgumentNullException(nameof(response));
            var value = response.GetResponseHeader("X-Has-More");
            if (string.IsNullOrWhiteSpace(value)) return null;

            bool hasMore;
            if (!bool.TryParse(value.Trim(), out hasMore))
                throw new InvalidOperationException("MDBList hat einen ungueltigen X-Has-More-Header geliefert: '" + value + "'.");
            return hasMore;
        }

        internal static MDBListAggregationResult<T> FetchAll<T>(
            string listName,
            CancellationToken cancellationToken,
            Func<int, MDBListPage<T>> fetchPage,
            Func<T, string> getStableIdentity)
        {
            if (fetchPage == null) throw new ArgumentNullException(nameof(fetchPage));
            if (getStableIdentity == null) throw new ArgumentNullException(nameof(getStableIdentity));

            var allItems = new List<T>();
            var firstSeen = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var diagnostics = new List<string>();
            var duplicateDetails = new List<string>();
            var duplicateCount = 0;
            var offset = 0;
            var apiPages = 0;

            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var page = fetchPage(offset);
                if (page == null)
                    throw new InvalidOperationException("MDBList hat eine leere Seitenantwort fuer '" + listName + "' geliefert.");

                apiPages++;
                var pageItems = page.Items ?? new List<T>();
                if (page.FetchedItemCount < 0 || pageItems.Count != page.FetchedItemCount)
                    throw new InvalidOperationException(
                        "MDBList-Liste '" + listName + "' ist unvollstaendig: Rohdatensaetze=" +
                        page.FetchedItemCount.ToString() + ", zugeordnete Eintraege=" + pageItems.Count.ToString() +
                        ", Offset=" + offset.ToString() + ".");

                if (pageItems.Count == 0)
                {
                    if (page.HasMore == true)
                        throw new InvalidOperationException(
                            "MDBList hat fuer '" + listName + "' weitere Eintraege angekuendigt, aber eine leere Seite geliefert (Offset=" +
                            offset.ToString() + ").");
                    break;
                }

                var uniqueOnPage = 0;
                var duplicatesOnPage = 0;
                for (var itemIndex = 0; itemIndex < pageItems.Count; itemIndex++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var item = pageItems[itemIndex];
                    if (item == null)
                        throw new InvalidOperationException("MDBList hat einen nicht zuordenbaren Eintrag in '" + listName + "' geliefert.");

                    var identity = getStableIdentity(item);
                    if (string.IsNullOrWhiteSpace(identity))
                        throw new InvalidOperationException("MDBList hat einen Eintrag ohne stabile Identitaet in '" + listName + "' geliefert.");
                    identity = identity.Trim();
                    string firstLocation;
                    if (firstSeen.TryGetValue(identity, out firstLocation))
                    {
                        duplicateCount++;
                        duplicatesOnPage++;
                        if (duplicateDetails.Count < 25)
                            duplicateDetails.Add(identity + " (zuerst " + firstLocation + "; erneut Seite " +
                                apiPages.ToString() + ", Offset " + offset.ToString() + ", Position " +
                                itemIndex.ToString() + ")");
                        continue;
                    }
                    firstSeen.Add(identity, "Seite " + apiPages.ToString() + ", Offset " + offset.ToString() +
                        ", Position " + itemIndex.ToString());
                    allItems.Add(item);
                    uniqueOnPage++;
                }

                diagnostics.Add("Seite " + apiPages.ToString() + " | Offset=" + offset.ToString() +
                    " | Roh=" + page.FetchedItemCount.ToString() + " | Neu=" + uniqueOnPage.ToString() +
                    " | Duplikate=" + duplicatesOnPage.ToString());
                if (!string.IsNullOrWhiteSpace(page.Diagnostic))
                    diagnostics.Add(page.Diagnostic);

                // X-Has-More is the documented continuation flag. If the header is absent,
                // keep requesting the next offset until MDBList returns an empty response.
                // This avoids mistaking a short but still non-final page for the end of a list.
                if (page.HasMore == false) break;

                if (offset > int.MaxValue - page.FetchedItemCount)
                    throw new InvalidOperationException("MDBList-Offset ist fuer '" + listName + "' ausserhalb des unterstuetzten Bereichs.");
                offset += page.FetchedItemCount;
            }

            if (duplicateCount > 0)
            {
                diagnostics.Add("Doppelte stabile Identitaeten uebersprungen=" + duplicateCount.ToString());
                if (duplicateDetails.Count > 0)
                    diagnostics.Add("Duplikatbeispiele: " + string.Join("; ", duplicateDetails));
                if (duplicateCount > duplicateDetails.Count)
                    diagnostics.Add("Weitere Duplikate nicht einzeln protokolliert=" +
                        (duplicateCount - duplicateDetails.Count).ToString());
            }
            return new MDBListAggregationResult<T>
            {
                Items = allItems,
                ApiPages = apiPages,
                DuplicateCount = duplicateCount,
                PageDiagnostics = string.Join(" || ", diagnostics)
            };
        }
    }
}
