using AtlasPay.Notification.Application.Observability;
using AtlasPay.Observability.Behaviors;
using AtlasPay.Notification.Application.Abstractions.Persistence;
using AtlasPay.Notification.Domain.Entities;

namespace AtlasPay.Notification.Application.Features.AccountNotificationPreferences.Commands;

public sealed class SetAccountNotificationPreferenceHandler(
    CommandMetricsBehavior metrics,
    IAccountNotificationPreferenceRepository repository,
    INotificationChannelRepository channelRepository,
    IUnitOfWork unitOfWork)
{
    public Task HandleAsync(
        SetAccountNotificationPreferenceCommand command,
        CancellationToken ct = default) =>
        metrics.ExecuteNotificationAsync(
            NotificationOperation.SetAccountNotificationPreference,
            (state, token) => ExecuteAsync(command, state, token),
            ct);

    private async Task ExecuteAsync(
        SetAccountNotificationPreferenceCommand command,
        CommandExecutionState state,
        CancellationToken ct)
    {
        var channel = await channelRepository.GetAsync(
            command.Channel, ct);

        if (channel is null)
            throw state.Reject(
                "Notification channel does not exist.");

        var preference = await repository.GetAsync(
                command.UserId,
                command.AccountId,
                command.NotificationType,
                command.Channel,
                ct);

        if (preference is null)
        {
            repository.Add(new AccountNotificationPreference(
                command.UserId,
                command.AccountId,
                command.NotificationType,
                command.Channel,
                command.Enabled));
        }
        else
        {
            preference.SetEnabled(command.Enabled);
        }

        await unitOfWork.SaveChangesAsync(ct);
    }
}