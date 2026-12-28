using Harmony.Application.Contracts.Messaging;
using Harmony.Application.Notifications.Email;
using Harmony.Application.Notifications.SearchIndex;
using Harmony.Domain.Enums;

namespace Harmony.Infrastructure.IntegrationTests.Harness
{
    /// <summary>
    /// A publisher that keeps every message instead of sending it, and whether the request's database transaction was
    /// still open when it was called (spec #35, FR-506 and NFR-504).
    /// </summary>
    public sealed class RecordingNotificationsPublisher(Func<bool> inTransaction) : INotificationsPublisher
    {
        private readonly List<Published> published = [];

        public IReadOnlyList<Published> Published => published;

        public Task PublishMessageAsync<T>(T message, NotificationType type, string routingKey) => Record(message!);

        public Task PublishEmailNotificationAsync<T>(T notification) where T : BaseEmailNotification => Record(notification);

        public Task PublishSearchIndexNotificationAsync<T>(T notification, string index) where T : BaseSearchIndexNotification =>
            Record(notification);

        private Task Record(object message)
        {
            published.Add(new Published(message, inTransaction()));
            return Task.CompletedTask;
        }
    }

    public sealed record Published(object Message, bool InTransaction);
}
