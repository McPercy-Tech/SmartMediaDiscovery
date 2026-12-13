using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using SmartMediaDiscovery.ChannelPoC;

internal static class Program
{
    private static int Main()
    {
        try
        {
            RunSinglePageScenario(250);
            RunSinglePageScenario(500);
            RunSinglePageScenario(1000);
            RunPagedScenario(1001);
            RunPagedScenario(2500);
            RunMissingHeaderScenario(250);
            RunMissingHeaderScenario(1001);
            RunEmptyFinalPageScenario();
            RunFailureScenario("announced empty page", token => offset =>
                Page(Array.Empty<int>(), 0, true));
            RunFailureScenario("raw/parsed count mismatch", token => offset =>
                Page(offset == 0 ? new[] { 1, 2 } : Array.Empty<int>(), 3, false));
            RunDuplicateAcrossPagesScenario();
            RunDuplicateWithinPageScenario();
            RunFailureScenario("missing stable identity", token => offset =>
                Page(new[] { 1 }, 1, false), _ => null);

            Console.WriteLine("MDBList pagination runtime tests: all scenarios passed.");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("MDBList pagination runtime tests FAILED: " + ex);
            return 1;
        }
    }

    private static void RunSinglePageScenario(int count)
    {
        var offsets = new List<int>();
        var result = MDBListPagination.FetchAll(
            "single-" + count.ToString(),
            CancellationToken.None,
            offset =>
            {
                offsets.Add(offset);
                return Page(Enumerable.Range(0, count).ToArray(), count, false);
            },
            value => value.ToString());

        Assert(result.Items.Count == count, "single page count " + count);
        Assert(result.ApiPages == 1, "single page count pages " + count);
        Assert(result.Items.SequenceEqual(Enumerable.Range(0, count)), "single page order " + count);
        Assert(offsets.SequenceEqual(new[] { 0 }), "single page offset " + count);
        Console.WriteLine("[OK] single page " + count.ToString());
    }

    private static void RunPagedScenario(int count)
    {
        var offsets = new List<int>();
        var result = MDBListPagination.FetchAll(
            "paged-" + count.ToString(),
            CancellationToken.None,
            offset =>
            {
                offsets.Add(offset);
                var remaining = count - offset;
                var size = Math.Min(MDBListPagination.ApiPageSize, Math.Max(0, remaining));
                var hasMore = offset + size < count;
                return Page(Enumerable.Range(offset, size).ToArray(), size, hasMore);
            },
            value => value.ToString());

        Assert(result.Items.Count == count, "paged count " + count);
        Assert(result.ApiPages == (int)Math.Ceiling(count / (double)MDBListPagination.ApiPageSize), "paged pages " + count);
        Assert(result.Items.SequenceEqual(Enumerable.Range(0, count)), "paged order " + count);
        Assert(offsets.SequenceEqual(Enumerable.Range(0, result.ApiPages).Select(x => x * MDBListPagination.ApiPageSize)), "paged offsets " + count);
        Console.WriteLine("[OK] paged " + count.ToString());
    }

    private static void RunMissingHeaderScenario(int count)
    {
        var offsets = new List<int>();
        var result = MDBListPagination.FetchAll(
            "missing-header-" + count.ToString(),
            CancellationToken.None,
            offset =>
            {
                offsets.Add(offset);
                var remaining = count - offset;
                var size = Math.Min(MDBListPagination.ApiPageSize, Math.Max(0, remaining));
                return Page(Enumerable.Range(offset, size).ToArray(), size, null);
            },
            value => value.ToString());

        Assert(result.Items.Count == count, "missing-header count " + count);
        Assert(offsets.Last() == count, "missing-header empty terminator " + count);
        Assert(result.ApiPages == (int)Math.Ceiling(count / (double)MDBListPagination.ApiPageSize) + 1, "missing-header pages " + count);
        Assert(result.Items.SequenceEqual(Enumerable.Range(0, count)), "missing-header order " + count);
        Console.WriteLine("[OK] missing X-Has-More header " + count.ToString());
    }

    private static void RunEmptyFinalPageScenario()
    {
        var result = MDBListPagination.FetchAll(
            "empty-final",
            CancellationToken.None,
            offset => offset == 0 ? Page(new[] { 1, 2, 3 }, 3, true) : Page(Array.Empty<int>(), 0, false),
            value => value.ToString());
        Assert(result.Items.SequenceEqual(new[] { 1, 2, 3 }), "empty final response");
        Assert(result.ApiPages == 2, "empty final page count");
        Console.WriteLine("[OK] ordinary empty final page terminates");
    }


    private static void RunDuplicateAcrossPagesScenario()
    {
        var offsets = new List<int>();
        var result = MDBListPagination.FetchAll(
            "duplicate-overlap",
            CancellationToken.None,
            offset =>
            {
                offsets.Add(offset);
                return offset == 0
                    ? Page(new[] { 1, 2 }, 2, true)
                    : Page(new[] { 2, 3 }, 2, false);
            },
            value => value.ToString());
        Assert(result.Items.SequenceEqual(new[] { 1, 2, 3 }), "duplicate overlap keeps first occurrence order");
        Assert(result.DuplicateCount == 1, "duplicate overlap count");
        Assert(result.ApiPages == 2, "duplicate overlap page count");
        Assert(offsets.SequenceEqual(new[] { 0, 2 }), "duplicate overlap offset advances by raw count");
        Console.WriteLine("[OK] duplicate identity across pages is skipped once");
    }

    private static void RunDuplicateWithinPageScenario()
    {
        var result = MDBListPagination.FetchAll(
            "duplicate-within-page",
            CancellationToken.None,
            offset => Page(new[] { 1, 2, 2, 3 }, 4, false),
            value => value.ToString());
        Assert(result.Items.SequenceEqual(new[] { 1, 2, 3 }), "same-page duplicate keeps first occurrence order");
        Assert(result.DuplicateCount == 1, "same-page duplicate count");
        Assert(result.ApiPages == 1, "same-page duplicate page count");
        Console.WriteLine("[OK] duplicate identity within one page is skipped once");
    }

    private static void RunFailureScenario(
        string name,
        Func<CancellationToken, Func<int, MDBListPage<int>>> createFetcher,
        Func<int, string> identity = null)
    {
        var threw = false;
        try
        {
            MDBListPagination.FetchAll(
                name,
                CancellationToken.None,
                createFetcher(CancellationToken.None),
                identity ?? (value => value.ToString()));
        }
        catch (InvalidOperationException)
        {
            threw = true;
        }
        Assert(threw, "expected failure: " + name);
        Console.WriteLine("[OK] fail-closed " + name);
    }

    private static MDBListPage<int> Page(int[] values, int fetchedCount, bool? hasMore)
    {
        return new MDBListPage<int>
        {
            Items = values,
            FetchedItemCount = fetchedCount,
            HasMore = hasMore,
            Diagnostic = "test"
        };
    }

    private static void Assert(bool condition, string name)
    {
        if (!condition) throw new InvalidOperationException("Assertion failed: " + name);
    }
}
