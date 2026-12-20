using AtlasPay.Notification.Application.Observability;
using AtlasPay.Observability.Behaviors;
using AtlasPay.Notification.Application.Abstractions.Persistence;

namespace AtlasPay.Notification.Application.Features.NotificationChannels.Commands;

public sealed class SetNotificationChannelStatusHandler(
    CommandMetricsBehavior metrics,
    INotificationChannelRepository repository,
    IUnitOfWork unitOfWork)
{
    public Task HandleAsync(
        SetNotificationChannelStatusCommand command,
        CancellationToken ct = default) =>
        metrics.ExecuteNotificationAsync(
            NotificationOperation.SetNotificationChannelStatus,
            (_, token) => ExecuteAsync(command, token),
            ct);

    private async Task ExecuteAsync(
        SetNotificationChannelStatusCommand command,
        CancellationToken ct)
    {
        var channel = await repository.GetAsync(command.Channel, ct)
            ?? throw new KeyNotFoundException(
                $"Channel {command.Channel} not found.");

        if (command.IsActive)
            channel.Activate();
        else
            channel.Deactivate();

        await unitOfWork.SaveChangesAsync(ct);
    }
}