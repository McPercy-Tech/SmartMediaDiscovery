using System;
using System.Collections.Generic;
using System.Runtime.Serialization;

namespace SmartMediaDiscovery.ChannelPoC
{
    [DataContract]
    internal sealed class SmdNotificationDatabase
    {
        [DataMember(Order = 1)] public int SchemaVersion { get; set; }
        [DataMember(Order = 2)] public List<SmdNotificationRecord> Notifications { get; set; }
        [DataMember(Order = 3)] public List<SmdTrackedRadarrMovie> TrackedRadarrMovies { get; set; }
        [DataMember(Order = 4)] public List<SmdTrackedSonarrSeries> TrackedSonarrSeries { get; set; }
        [DataMember(Order = 5)] public List<SmdTrackedLidarrArtist> TrackedLidarrArtists { get; set; }

        public SmdNotificationDatabase()
        {
            SchemaVersion = 1;
            Notifications = new List<SmdNotificationRecord>();
            TrackedRadarrMovies = new List<SmdTrackedRadarrMovie>();
            TrackedSonarrSeries = new List<SmdTrackedSonarrSeries>();
            TrackedLidarrArtists = new List<SmdTrackedLidarrArtist>();
        }
    }

    [DataContract]
    internal sealed class SmdNotificationRecord
    {
        [DataMember(Order = 1)] public string Id { get; set; }
        [DataMember(Order = 2)] public string Title { get; set; }
        [DataMember(Order = 3)] public string Message { get; set; }
        [DataMember(Order = 4)] public string Status { get; set; }
        [DataMember(Order = 5)] public DateTime CreatedUtc { get; set; }
        [DataMember(Order = 6)] public string Source { get; set; }
        [DataMember(Order = 7)] public string PosterUrl { get; set; }
        [DataMember(Order = 8)] public string OriginDeviceId { get; set; }
        [DataMember(Order = 9)] public string OriginClient { get; set; }
        [DataMember(Order = 10)] public string OriginDeviceName { get; set; }
        [DataMember(Order = 11)] public bool OriginCaptureAttempted { get; set; }
    }

    [DataContract]
    internal sealed class SmdTrackedRadarrMovie
    {
        [DataMember(Order = 1)] public int RadarrMovieId { get; set; }
        [DataMember(Order = 2)] public string ImdbId { get; set; }
        [DataMember(Order = 3)] public string TmdbId { get; set; }
        [DataMember(Order = 4)] public string Title { get; set; }
        [DataMember(Order = 5)] public int? Year { get; set; }
        [DataMember(Order = 6)] public DateTime RequestedUtc { get; set; }
        [DataMember(Order = 7)] public long LastProcessedHistoryId { get; set; }
        [DataMember(Order = 8)] public string LastQueueState { get; set; }
        [DataMember(Order = 9)] public bool DownloadStartedNotified { get; set; }
        [DataMember(Order = 10)] public bool HasGrabbed { get; set; }
        [DataMember(Order = 11)] public int FailedDownloadCount { get; set; }
        [DataMember(Order = 12)] public bool SearchNotFoundReported { get; set; }
        [DataMember(Order = 13)] public bool IsCompleted { get; set; }
        [DataMember(Order = 14)] public DateTime LastObservedUtc { get; set; }
        [DataMember(Order = 15)] public string PosterUrl { get; set; }
        [DataMember(Order = 16)] public string OriginDeviceId { get; set; }
        [DataMember(Order = 17)] public string OriginClient { get; set; }
        [DataMember(Order = 18)] public string OriginDeviceName { get; set; }
        [DataMember(Order = 19)] public bool OriginCaptureAttempted { get; set; }
        [DataMember(Order = 20)] public bool SearchCommandSeen { get; set; }
        [DataMember(Order = 21)] public string SearchCommandStatus { get; set; }
        [DataMember(Order = 22)] public DateTime? SearchCommandEndedUtc { get; set; }
        [DataMember(Order = 23)] public string SearchCommandException { get; set; }
        [DataMember(Order = 24)] public string SearchCommandResult { get; set; }
        [DataMember(Order = 25)] public DateTime? QueueEmptySinceUtc { get; set; }
    }


    [DataContract]
    internal sealed class SmdTrackedSonarrSeries
    {
        [DataMember(Order = 1)] public int SonarrSeriesId { get; set; }
        [DataMember(Order = 2)] public string TvdbId { get; set; }
        [DataMember(Order = 3)] public string Title { get; set; }
        [DataMember(Order = 4)] public int? Year { get; set; }
        [DataMember(Order = 5)] public DateTime RequestedUtc { get; set; }
        [DataMember(Order = 6)] public string NotificationId { get; set; }
        [DataMember(Order = 7)] public List<int> TargetEpisodeIds { get; set; }
        [DataMember(Order = 8)] public bool TargetEpisodesCaptured { get; set; }
        [DataMember(Order = 9)] public bool SearchCommandSeen { get; set; }
        [DataMember(Order = 10)] public string SearchCommandStatus { get; set; }
        [DataMember(Order = 11)] public DateTime? SearchCommandEndedUtc { get; set; }
        [DataMember(Order = 12)] public string SearchCommandException { get; set; }
        [DataMember(Order = 13)] public DateTime? QueueEmptySinceUtc { get; set; }
        [DataMember(Order = 14)] public bool IsCompleted { get; set; }
        [DataMember(Order = 15)] public DateTime LastObservedUtc { get; set; }
        [DataMember(Order = 16)] public string OriginDeviceId { get; set; }
        [DataMember(Order = 17)] public string OriginClient { get; set; }
        [DataMember(Order = 18)] public string OriginDeviceName { get; set; }
        [DataMember(Order = 19)] public bool OriginCaptureAttempted { get; set; }
        [DataMember(Order = 20)] public string PosterUrl { get; set; }
    }


    [DataContract]
    internal sealed class SmdTrackedLidarrArtist
    {
        [DataMember(Order = 1)] public int LidarrArtistId { get; set; }
        [DataMember(Order = 2)] public string MusicBrainzId { get; set; }
        [DataMember(Order = 3)] public string Title { get; set; }
        [DataMember(Order = 4)] public DateTime RequestedUtc { get; set; }
        [DataMember(Order = 5)] public string NotificationId { get; set; }
        [DataMember(Order = 6)] public bool DownloadStartedNotified { get; set; }
        [DataMember(Order = 7)] public bool IsCompleted { get; set; }
        [DataMember(Order = 8)] public DateTime? QueueEmptySinceUtc { get; set; }
        [DataMember(Order = 9)] public DateTime LastObservedUtc { get; set; }
        [DataMember(Order = 10)] public string PosterUrl { get; set; }
        [DataMember(Order = 11)] public string OriginDeviceId { get; set; }
        [DataMember(Order = 12)] public string OriginClient { get; set; }
        [DataMember(Order = 13)] public string OriginDeviceName { get; set; }
        [DataMember(Order = 14)] public bool OriginCaptureAttempted { get; set; }
    }

    [DataContract]
    internal sealed class SonarrHistoryRecord
    {
        [DataMember(Name = "id")] public long Id { get; set; }
        [DataMember(Name = "seriesId")] public int? SeriesId { get; set; }
        [DataMember(Name = "episodeId")] public int? EpisodeId { get; set; }
        [DataMember(Name = "eventType")] public string EventType { get; set; }
        [DataMember(Name = "date")] public string DateRaw { get; set; }
        [IgnoreDataMember] public DateTime Date { get { return RadarrApiDateTime.ParseUtcOrMinValue(DateRaw); } }
        [DataMember(Name = "sourceTitle")] public string SourceTitle { get; set; }
        [DataMember(Name = "downloadId")] public string DownloadId { get; set; }
        [DataMember(Name = "data")] public Dictionary<string, string> Data { get; set; }
    }

    [DataContract]
    internal sealed class SonarrEpisodeRecord
    {
        [DataMember(Name = "id")] public int Id { get; set; }
        [DataMember(Name = "seriesId")] public int? SeriesId { get; set; }
        [DataMember(Name = "seasonNumber")] public int SeasonNumber { get; set; }
        [DataMember(Name = "episodeNumber")] public int EpisodeNumber { get; set; }
        [DataMember(Name = "monitored")] public bool Monitored { get; set; }
        [DataMember(Name = "hasFile")] public bool HasFile { get; set; }
        [DataMember(Name = "airDateUtc")] public string AirDateUtc { get; set; }
        [DataMember(Name = "airDate")] public string AirDate { get; set; }
        [DataMember(Name = "title")] public string Title { get; set; }
    }

    [DataContract]
    internal sealed class SonarrCommandRecord
    {
        [DataMember(Name = "id")] public int Id { get; set; }
        [DataMember(Name = "name")] public string Name { get; set; }
        [DataMember(Name = "commandName")] public string CommandName { get; set; }
        [DataMember(Name = "status")] public string Status { get; set; }
        [DataMember(Name = "message")] public string Message { get; set; }
        [DataMember(Name = "queued")] public string QueuedRaw { get; set; }
        [DataMember(Name = "started")] public string StartedRaw { get; set; }
        [DataMember(Name = "ended")] public string EndedRaw { get; set; }
        [IgnoreDataMember] public DateTime Queued { get { return RadarrApiDateTime.ParseUtcOrMinValue(QueuedRaw); } }
        [IgnoreDataMember] public DateTime? Ended { get { return RadarrApiDateTime.ParseNullableUtc(EndedRaw); } }
        [DataMember(Name = "exception")] public string Exception { get; set; }
        [DataMember(Name = "body")] public SonarrCommandBody Body { get; set; }
    }

    [DataContract]
    internal sealed class SonarrCommandBody
    {
        [DataMember(Name = "seriesId")] public int? SeriesId { get; set; }
        [DataMember(Name = "seriesIds")] public List<int> SeriesIds { get; set; }
        [DataMember(Name = "episodeIds")] public List<int> EpisodeIds { get; set; }
    }

    [DataContract]
    internal sealed class SonarrQueueResponse
    {
        [DataMember(Name = "page")] public int Page { get; set; }
        [DataMember(Name = "pageSize")] public int PageSize { get; set; }
        [DataMember(Name = "totalRecords")] public int TotalRecords { get; set; }
        [DataMember(Name = "records")] public List<SonarrQueueRecord> Records { get; set; }
    }

    [DataContract]
    internal sealed class SonarrQueueRecord
    {
        [DataMember(Name = "id")] public int Id { get; set; }
        [DataMember(Name = "seriesId")] public int? SeriesId { get; set; }
        [DataMember(Name = "episodeId")] public int? EpisodeId { get; set; }
        [DataMember(Name = "title")] public string Title { get; set; }
        [DataMember(Name = "status")] public string Status { get; set; }
        [DataMember(Name = "trackedDownloadStatus")] public string TrackedDownloadStatus { get; set; }
        [DataMember(Name = "trackedDownloadState")] public string TrackedDownloadState { get; set; }
        [DataMember(Name = "errorMessage")] public string ErrorMessage { get; set; }
        [DataMember(Name = "downloadId")] public string DownloadId { get; set; }
        [DataMember(Name = "downloadClient")] public string DownloadClient { get; set; }
        [DataMember(Name = "indexer")] public string Indexer { get; set; }
    }

    [DataContract]
    internal sealed class RadarrHistoryRecord
    {
        [DataMember(Name = "id")] public long Id { get; set; }
        [DataMember(Name = "movieId")] public int MovieId { get; set; }
        [DataMember(Name = "eventType")] public string EventType { get; set; }
        [DataMember(Name = "date")] public string DateRaw { get; set; }
        [IgnoreDataMember]
        public DateTime Date { get { return RadarrApiDateTime.ParseUtcOrMinValue(DateRaw); } }
        [DataMember(Name = "sourceTitle")] public string SourceTitle { get; set; }
        [DataMember(Name = "downloadId")] public string DownloadId { get; set; }
        [DataMember(Name = "data")] public Dictionary<string, string> Data { get; set; }
    }

    [DataContract]
    internal sealed class RadarrQueueResponse
    {
        [DataMember(Name = "records")] public List<RadarrQueueRecord> Records { get; set; }
    }

    [DataContract]
    internal sealed class RadarrQueueRecord
    {
        [DataMember(Name = "id")] public int Id { get; set; }
        [DataMember(Name = "movieId")] public int? MovieId { get; set; }
        [DataMember(Name = "title")] public string Title { get; set; }
        [DataMember(Name = "status")] public string Status { get; set; }
        [DataMember(Name = "trackedDownloadStatus")] public string TrackedDownloadStatus { get; set; }
        [DataMember(Name = "trackedDownloadState")] public string TrackedDownloadState { get; set; }
        [DataMember(Name = "errorMessage")] public string ErrorMessage { get; set; }
        [DataMember(Name = "downloadId")] public string DownloadId { get; set; }
        [DataMember(Name = "downloadClient")] public string DownloadClient { get; set; }
        [DataMember(Name = "indexer")] public string Indexer { get; set; }
        [DataMember(Name = "statusMessages")] public List<RadarrQueueStatusMessage> StatusMessages { get; set; }
    }

    [DataContract]
    internal sealed class RadarrQueueStatusMessage
    {
        [DataMember(Name = "title")] public string Title { get; set; }
        [DataMember(Name = "messages")] public List<string> Messages { get; set; }
    }

    [DataContract]
    internal sealed class RadarrCommandRecord
    {
        [DataMember(Name = "id")] public int Id { get; set; }
        [DataMember(Name = "name")] public string Name { get; set; }
        [DataMember(Name = "commandName")] public string CommandName { get; set; }
        [DataMember(Name = "status")] public string Status { get; set; }
        [DataMember(Name = "result")] public string Result { get; set; }
        [DataMember(Name = "queued")] public string QueuedRaw { get; set; }
        [DataMember(Name = "started")] public string StartedRaw { get; set; }
        [DataMember(Name = "ended")] public string EndedRaw { get; set; }
        [IgnoreDataMember]
        public DateTime Queued { get { return RadarrApiDateTime.ParseUtcOrMinValue(QueuedRaw); } }
        [IgnoreDataMember]
        public DateTime? Started { get { return RadarrApiDateTime.ParseNullableUtc(StartedRaw); } }
        [IgnoreDataMember]
        public DateTime? Ended { get { return RadarrApiDateTime.ParseNullableUtc(EndedRaw); } }
        [DataMember(Name = "exception")] public string Exception { get; set; }
        [DataMember(Name = "body")] public RadarrCommandBody Body { get; set; }
    }

    [DataContract]
    internal sealed class RadarrCommandBody
    {
        [DataMember(Name = "movieIds")] public List<int> MovieIds { get; set; }
        [DataMember(Name = "movieId")] public int? MovieId { get; set; }
    }

    [DataContract]
    internal sealed class EmbySessionInfo
    {
        [DataMember(Name = "Id")] public string Id { get; set; }
        [DataMember(Name = "Client")] public string Client { get; set; }
        [DataMember(Name = "DeviceName")] public string DeviceName { get; set; }
        [DataMember(Name = "DeviceId")] public string DeviceId { get; set; }
        [DataMember(Name = "SupportedCommands")] public List<string> SupportedCommands { get; set; }
    }
}
