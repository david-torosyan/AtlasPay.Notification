using System.Diagnostics;
using System.Text;
using AtlasPay.Observability.Tracing;
using Confluent.Kafka;

namespace AtlasPay.Notification.Worker;

internal static class MessageTracing
{
    public static Activity? Start(string name, string? parent, string? state,
        ActivityKind kind = ActivityKind.Internal)
    {
        ActivityContext context = default;
        if (parent is { Length: 55 } && parent.StartsWith("00-", StringComparison.Ordinal))
            new TraceContext(parent, SafeState(state)).TryRestore(out context);

        return AtlasPayActivitySource.Source.StartActivity(name, kind, context);
    }

    private static string? SafeState(string? value) =>
        value is { Length: > 0 and <= 512 } && value.All(c => c is >= ' ' and <= '~')
            ? value : null;

    public static Activity? Produce(Headers headers, string name)
    {
        var span = AtlasPayActivitySource.Source.StartActivity(name, ActivityKind.Producer);
        span?.SetTag("messaging.system", "kafka");
        span?.SetTag("messaging.operation.type", "send");

        if (TraceContext.CaptureCurrent() is { } context)
        {
            headers.Add("traceparent", Encoding.ASCII.GetBytes(context.TraceParent));
            if (SafeState(context.TraceState) is { } state)
                headers.Add("tracestate", Encoding.ASCII.GetBytes(state));
        }

        return span;
    }

    public static bool IsTraceHeader(string key) =>
        key.Equals("traceparent", StringComparison.OrdinalIgnoreCase) ||
        key.Equals("tracestate", StringComparison.OrdinalIgnoreCase);

    public static Activity? Consume(Headers? headers, string source)
    {
        var span = Start("kafka.process", Read(headers, "traceparent"),
            Read(headers, "tracestate"), ActivityKind.Consumer);
        span?.SetTag("messaging.system", "kafka");
        span?.SetTag("messaging.operation.type", "process");
        span?.SetTag("atlaspay.source", source);
        return span;
    }

    private static string? Read(Headers? headers, string key)
    {
        if (headers is null)
            return null;

        string? value = null;
        foreach (var header in headers)
        {
            if (!key.Equals(header.Key, StringComparison.OrdinalIgnoreCase))
                continue;

            if (value != null || header.GetValueBytes() is not { Length: > 0 and <= 512 } bytes ||
                bytes.Any(b => b is < 32 or > 126))
                return null;

            value = Encoding.ASCII.GetString(bytes);
        }
        return value;
    }
}
