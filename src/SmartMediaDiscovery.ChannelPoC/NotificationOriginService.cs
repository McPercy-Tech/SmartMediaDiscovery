using System;
using MediaBrowser.Controller.Api;
using MediaBrowser.Controller.Net;
using MediaBrowser.Model.Services;

namespace SmartMediaDiscovery.ChannelPoC
{
    [Route("/SMD/NotificationOrigin", "POST")]
    public sealed class RecordSmdNotificationOriginRequest : IReturn<RecordSmdNotificationOriginResponse>
    {
        public Guid UserId { get; set; }
        public long ItemId { get; set; }
        public string DeviceId { get; set; }
        public string Client { get; set; }
        public string DeviceName { get; set; }
    }

    public sealed class RecordSmdNotificationOriginResponse
    {
        public bool Recorded { get; set; }
    }

    /// <summary>
    /// Stores the authenticated device identity for one favorite action. The Gateway
    /// calls this immediately before forwarding the original FavoriteItems request.
    /// </summary>
    [Authenticated]
    public sealed class NotificationOriginService : BaseApiService
    {
        public object Post(RecordSmdNotificationOriginRequest request)
        {
            if (request == null || request.UserId == Guid.Empty || request.ItemId <= 0 ||
                string.IsNullOrWhiteSpace(request.DeviceId))
                throw new ArgumentException("Benutzer-, Film- oder Geräte-ID fehlt.");

            // Never trust the user id supplied by the Gateway without checking it
            // against the authenticated Emby token used for this internal call.
            var user = GetUserForRequest(request.UserId.ToString("D"), false);
            if (user == null || user.Id != request.UserId)
                throw new UnauthorizedAccessException("Der Emby-Benutzer konnte nicht bestätigt werden.");

            NotificationOriginStore.Record(user.Id, request.ItemId, request.DeviceId,
                request.Client, request.DeviceName);
            return new RecordSmdNotificationOriginResponse { Recorded = true };
        }
    }
}
