using AtlasPay.Observability.Tracing;
using AtlasPay.Notification.Application.Exceptions;
using AtlasPay.Notification.Worker.Exceptions;
using System.Text.Json;
using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace AtlasPay.Notification.Worker;

public enum EventSource { Finance, Identity, Deferred }
public enum AttemptOutcome { Success, Error, Cancelled, Replayed, Deferred, Rejected, LeaseLost }

public sealed class NotificationWorkerMetrics
{
    public const string MeterName = "AtlasPay.Notification.Worker";

    private readonly Counter<long> _consumed;
    private readonly Counter<long> _events;
    private readonly Histogram<double> _eventDuration;
    private readonly Counter<long> _deliveries;
    private readonly Histogram<double> _deliveryDuration;
    private readonly Counter<long> _retries;

    public NotificationWorkerMetrics(IMeterFactory factory)
    {
        var meter = factory.Create(MeterName);
        _consumed = meter.CreateCounter<long>("atlaspay.kafka.consumptions", "{message}");
        _events = meter.CreateCounter<long>("atlaspay.event.processing.attempts", "{attempt}");
        _eventDuration = meter.CreateHistogram<double>("atlaspay.event.processing.duration", "s");
        _deliveries = meter.CreateCounter<long>("atlaspay.notification.deliveries", "{delivery}");
        _deliveryDuration = meter.CreateHistogram<double>("atlaspay.notification.delivery.duration", "s");
        _retries = meter.CreateCounter<long>("atlaspay.retry.attempts", "{attempt}");
    }

    public void RecordConsumed(EventSource source) =>
        _consumed.Add(1, new KeyValuePair<string, object?>("source", source.ToString().ToLowerInvariant()));

    public async Task MeasureProcessingAsync(
        EventSource source,
        bool retry,
        Func<Task> process,
        CancellationToken ct)
    {
        using var span = AtlasPayActivitySource.Source.StartActivity("notification.event");
        using var measurement = StartEvent(source, retry);
        try
        {
            await process();
            measurement.Outcome = AttemptOutcome.Success;
        }
        catch (Exception ex)
        {
            measurement.Outcome = ex switch
            {
                OperationCanceledException when ct.IsCancellationRequested => AttemptOutcome.Cancelled,
                NotificationAlreadyExistsException => AttemptOutcome.Replayed,
                CustomerMappingNotFoundException => AttemptOutcome.Deferred,
                JsonException => AttemptOutcome.Rejected,
                NotSupportedException when source == EventSource.Finance => AttemptOutcome.Rejected,
                ArgumentException when source == EventSource.Identity => AttemptOutcome.Rejected,
                _ => AttemptOutcome.Error
            };
            throw;
        }
    }

    public Attempt StartEvent(EventSource source, bool retry) =>
        Start(_events, _eventDuration, source.ToString().ToLowerInvariant(), retry);

    public Attempt StartDelivery(bool retry) =>
        Start(_deliveries, _deliveryDuration, "delivery", retry);

    private Attempt Start(Counter<long> count, Histogram<double> duration, string source, bool retry)
    {
        if (retry)
            _retries.Add(1, new KeyValuePair<string, object?>("source", source));

        return new Attempt(count, duration, source, retry);
    }

    public sealed class Attempt(Counter<long> count, Histogram<double> duration, string source, bool retry) : IDisposable
    {
        private readonly Activity? _span = Activity.Current?
            .SetTag("atlaspay.source", source)
            .SetTag("atlaspay.retry", retry);

        private readonly long _started = Stopwatch.GetTimestamp();
        public AttemptOutcome Outcome { get; set; } = AttemptOutcome.Error;

        public void Dispose()
        {
            _span?.SetTag("atlaspay.outcome", Outcome.ToString());
            if (Outcome is AttemptOutcome.Error or AttemptOutcome.LeaseLost or AttemptOutcome.Rejected)
                _span?.SetStatus(ActivityStatusCode.Error);

            var elapsed = Stopwatch.GetElapsedTime(_started);
            var tags = new TagList
            {
                { "source", source },
                { "outcome", Outcome == AttemptOutcome.LeaseLost ? "lease_lost" : Outcome.ToString().ToLowerInvariant() }
            };
            count.Add(1, tags);
            duration.Record(elapsed.TotalSeconds, tags);
        }
    }
}
