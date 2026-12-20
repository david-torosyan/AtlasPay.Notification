using AtlasPay.Observability.Behaviors;
using AtlasPay.Observability.Metrics;

namespace AtlasPay.Notification.Application.Observability;

internal enum NotificationOperation
{
    SetAccountNotificationPreference,
    SetNotificationPreference,
    SetNotificationChannelStatus
}

internal static class CommandExecution
{
    internal static Task ExecuteNotificationAsync(
        this CommandMetricsBehavior metrics,
        NotificationOperation operation,
        Func<CommandExecutionState, CancellationToken, Task> next,
        CancellationToken ct)
    {
        var state = new CommandExecutionState();
        return metrics.ExecuteAsync(
            operation,
            async token =>
            {
                await next(state, token);
                return CommandOutcome.Success;
            },
            classifyException: state.Classify,
            classifyResult: outcome => outcome,
            ct: ct);
    }
}

internal sealed class CommandExecutionState
{
    private Exception? _rejection;

    internal InvalidOperationException Reject(string message)
    {
        var exception = new InvalidOperationException(message);
        _rejection = exception;
        return exception;
    }

    internal CommandOutcome Classify(Exception exception) => exception switch
    {
        OperationCanceledException => CommandOutcome.Cancelled,
        ArgumentException or KeyNotFoundException or UnauthorizedAccessException => CommandOutcome.Rejected,
        _ when exception == _rejection => CommandOutcome.Rejected,
        _ => CommandOutcome.Error
    };
}
