using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Controller.Api;
using MediaBrowser.Controller.Channels;
using MediaBrowser.Controller.Net;
using MediaBrowser.Model.Services;

namespace SmartMediaDiscovery.ChannelPoC
{
    [Route("/SMD/Sonarr/Search", "GET")]
    public sealed class SearchSonarrSeriesRequest : IReturn<SonarrSearchApiResponse>
    {
        public string Term { get; set; }
    }

    [Authenticated]
    public sealed class SonarrSearchService : BaseApiService
    {
        private readonly IChannelManager _channelManager;
        public SonarrSearchService(IChannelManager channelManager) { _channelManager = channelManager; }
        public async Task<object> Get(SearchSonarrSeriesRequest request)
        {
            var term = request == null ? null : request.Term;
            return await SonarrSearchRunner.ExecuteAsync(term, _channelManager, Logger, CancellationToken.None).ConfigureAwait(false);
        }
    }

    public sealed class SonarrSearchApiResponse
    {
        public string SearchId { get; set; }
        public string Term { get; set; }
        public int ResultCount { get; set; }
        public bool ChannelRefreshTriggered { get; set; }
        public string ChannelRefreshError { get; set; }
        public long DurationMilliseconds { get; set; }
        public long RefreshWaitMilliseconds { get; set; }
        public long RefreshDurationMilliseconds { get; set; }
        public long PresenceWarmupDurationMilliseconds { get; set; }
        public string PresenceWarmupStatus { get; set; }
        public System.Collections.Generic.List<SonarrSearchSeriesSummary> Results { get; set; }
    }

    public sealed class SonarrSearchSeriesSummary
    {
        public string Title { get; set; }
        public int Year { get; set; }
        public int TvdbId { get; set; }
        public int TmdbId { get; set; }
        public string ImdbId { get; set; }
        public string PosterUrl { get; set; }
    }
}
