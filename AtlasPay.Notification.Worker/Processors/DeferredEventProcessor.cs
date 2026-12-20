
using AtlasPay.Notification.Application.Abstractions.Persistence;
using AtlasPay.Notification.Application.Exceptions;
using AtlasPay.Notification.Worker.Exceptions;

namespace AtlasPay.Notification.Worker.Processors;

public sealed class DeferredEventProcessor(
    NotificationWorkerMetrics metrics,
    IServiceScopeFactory scopeFactory,
    ILogger<DeferredEventProcessor> logger)
    : BackgroundService
{
    private static readonly TimeSpan PollInterval =
        TimeSpan.FromSeconds(10);

    private static readonly TimeSpan LeaseDuration =
        TimeSpan.FromMinutes(2);

    private readonly string _workerId = $"worker-{Guid.NewGuid()}";
    private readonly int _batchSize = 1;

    protected override async Task ExecuteAsync(
        CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(PollInterval);

        try
        {
            do
            {
                await ProcessDueEventsAsync(stoppingToken);
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException)
            when (stoppingToken.IsCancellationRequested)
        {
            // Normal shutdown.
        }
    }

    private async Task ProcessDueEventsAsync(CancellationToken ct)
    {
        IReadOnlyList<(Guid EventId, Guid ClaimId, bool Retry, string? Parent, string? State)> claims;

        using (OpenTelemetry.SuppressInstrumentationScope.Begin())
        await using (var scope = scopeFactory.CreateAsyncScope())
        {
            var repository = scope.ServiceProvider
                .GetRequiredService<IDeferredEventRepository>();

            var events = await repository.ClaimDueEventsAsync(
                _workerId,
                _batchSize,
                LeaseDuration,
                ct);

            claims = events
                .Select(x => (x.EventId, x.ClaimId!.Value, x.AttemptCount > 0, x.TraceParent, x.TraceState))
                .ToArray();
        }

        foreach (var (eventId, claimId, retry, parent, state) in claims)
        {
            ct.ThrowIfCancellationRequested();

            using var span = MessageTracing.Start("notification.deferred", parent, state);
            await ProcessEventAsync(eventId, claimId, retry, ct);
        }
    }

    private async Task ProcessEventAsync(
        Guid eventId,
        Guid claimId,
        bool retry,
        CancellationToken ct)
    {
        using var measurement = metrics.StartEvent(EventSource.Deferred, retry);
        try
        {
            var completed = await ProcessAndCompleteAsync(
                eventId,
                claimId,
                ct);

            measurement.Outcome = completed ? AttemptOutcome.Success : AttemptOutcome.LeaseLost;
            if (completed)
            {
                logger.LogInformation(
                    "Successfully processed deferred event {EventId}",
                    eventId);
            }
        }
        catch (OperationCanceledException)
            when (ct.IsCancellationRequested)
        {
            measurement.Outcome = AttemptOutcome.Cancelled;
            throw;
        }
        catch (DeferredEventClaimLostException)
        {
            measurement.Outcome = AttemptOutcome.LeaseLost;
            logger.LogWarning(
                "Claim lost for deferred event {EventId}",
                eventId);
        }
        catch (NotificationAlreadyExistsException)
        {
            var completed = await CompleteAlreadyProcessedAsync(
                eventId,
                claimId,
                ct);

            measurement.Outcome = completed ? AttemptOutcome.Replayed : AttemptOutcome.LeaseLost;
            if (completed)
            {
                logger.LogInformation(
                    "Duplicate notification for event {EventId}; deferred event completed",
                    eventId);
            }
            else
            {
                logger.LogWarning(
                    "Cannot complete duplicate event {EventId}: claim lost",
                    eventId);
            }
        }
        catch (Exception ex)
        {
            if (ex is CustomerMappingNotFoundException)
            {
                logger.LogWarning(
                    "Customer mapping still missing for event {EventId}",
                    eventId);
            }
            else
            {
                logger.LogError(
                    ex,
                    "Failed to process deferred event {EventId}",
                    eventId);
            }

            await ScheduleRetryAsync(
                eventId,
                claimId,
                ex.Message,
                ct);
        }
    }

    private async Task<bool> ProcessAndCompleteAsync(
        Guid eventId,
        Guid claimId,
        CancellationToken ct)
    {
        await using var scope = scopeFactory.CreateAsyncScope();

        var repository = scope.ServiceProvider
            .GetRequiredService<IDeferredEventRepository>();

        var unitOfWork = scope.ServiceProvider
            .GetRequiredService<IUnitOfWork>();

        var processor = scope.ServiceProvider
            .GetRequiredService<FinanceEventProcessor>();

        var deferredEvent = await repository.GetByIdAsync(eventId, ct);

        if (deferredEvent is null ||
            deferredEvent.ClaimId != claimId ||
            deferredEvent.LockedUntil <= DateTime.UtcNow)
        {
            return false;
        }

        await using var transaction =
            await unitOfWork.BeginTransactionAsync(ct);

        await processor.ProcessAsync(
            deferredEvent.EventType,
            deferredEvent.Payload,
            ct);

        var completed = await repository.CompleteAsync(
            eventId,
            claimId,
            ct);

        if (!completed)
        {
            throw new DeferredEventClaimLostException(eventId);
        }

        await unitOfWork.SaveChangesAsync(ct);

        await transaction.CommitAsync(ct);

        return true;
    }

    private async Task<bool> CompleteAlreadyProcessedAsync(
        Guid eventId,
        Guid claimId,
        CancellationToken ct)
    {
        await using var scope = scopeFactory.CreateAsyncScope();

        var repository = scope.ServiceProvider
            .GetRequiredService<IDeferredEventRepository>();

        return await repository.CompleteAsync(
            eventId,
            claimId,
            ct);
    }

    private async Task ScheduleRetryAsync(
        Guid eventId,
        Guid claimId,
        string error,
        CancellationToken ct)
    {
        await using var scope = scopeFactory.CreateAsyncScope();

        var repository = scope.ServiceProvider
            .GetRequiredService<IDeferredEventRepository>();

        var scheduled = await repository.ScheduleRetryAsync(
            eventId,
            claimId,
            error,
            ct);

        if (!scheduled)
        {
            logger.LogWarning(
                "Cannot schedule retry for event {EventId}: claim lost",
                eventId);
        }
    }
}
