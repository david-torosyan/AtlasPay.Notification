using AtlasPay.Observability.Tracing;

using AtlasPay.Notification.Application.Abstractions.Persistence;

namespace AtlasPay.Notification.Infrastructure.Persistence.Repositories;

public sealed class NotificationRepository(
    NotificationDbContext dbContext)
    : INotificationRepository
{
    public void Add(NotificationEntity notification)
    {
        var context = TraceContext.CaptureCurrent();
        foreach (var delivery in notification.Deliveries)
            delivery.SetTraceContext(context?.TraceParent, context?.TraceState);
        dbContext.Notifications.Add(notification);
    }
}