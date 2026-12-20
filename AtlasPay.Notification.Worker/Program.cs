using Npgsql;
using OpenTelemetry.Trace;
using AtlasPay.Observability.Tracing;
using AtlasPay.Notification.Infrastructure.Observability;
using AtlasPay.Notification.Worker;
using AtlasPay.Observability;
using AtlasPay.Observability.Metrics;
using Amazon.SimpleEmail;
using AtlasPay.Notification.Application.Abstractions.Delivery;
using AtlasPay.Notification.Application.Abstractions.Persistence;
using AtlasPay.Notification.Application.Features.CustomerUserMappings.Commands.RegisterCustomerUser;
using AtlasPay.Notification.Application.Features.DeferredEvents.Commands;
using AtlasPay.Notification.Application.Features.Notifications.Commands;
using AtlasPay.Notification.Infrastructure;
using AtlasPay.Notification.Infrastructure.Delivery;
using AtlasPay.Notification.Infrastructure.Persistence.Repositories;
using AtlasPay.Notification.Worker.Configuration;
using AtlasPay.Notification.Worker.Consumers;
using AtlasPay.Notification.Worker.Delivery;
using AtlasPay.Notification.Worker.Kafka;
using AtlasPay.Notification.Worker.Mappers;
using AtlasPay.Notification.Worker.Processors;
using AtlasPay.Notification.Worker.Publishers;
using OpenTelemetry.Exporter;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;

var builder = Host.CreateApplicationBuilder(args);
builder.Logging.AddAtlasPayLogging();

builder.Services.AddInfrastructure(builder.Configuration);

builder.Services
    .AddOptions<KafkaSettings>()
    .Bind(builder.Configuration.GetSection(KafkaSettings.SectionName))
    .Validate(Validations.ValidateKafkaSettings)
    .ValidateOnStart();

builder.Services.AddSingleton<KafkaConsumerFactory>();
builder.Services.AddSingleton<DeadLetterPublisher>();
if (builder.Environment.IsDevelopment())
{
    builder.Services.AddScoped<IEmailProvider, SmtpEmailProvider>();
}
else
{
    builder.Services.AddSingleton<IAmazonSimpleEmailService, AmazonSimpleEmailServiceClient>();
    builder.Services.AddScoped<IEmailProvider, SesEmailProvider>();
}

builder.Services.AddScoped<ProcessFinancialEventHandler>();
builder.Services.AddScoped<DeferFinancialEventHandler>();
builder.Services.AddScoped<FinanceEventMapper>();
builder.Services.AddScoped<FinanceEventProcessor>();

builder.Services.AddScoped<INotificationDeliveryRepository, NotificationDeliveryRepository>();
builder.Services.AddScoped<INotificationSender, EmailNotificationSender>();
builder.Services.AddScoped<ICustomerUserMappingRepository,CustomerUserMappingRepository>();
builder.Services.AddScoped<RegisterCustomerUserHandler>();
builder.Services.AddScoped<NotificationDeliveryProcessor>();

builder.Services.AddHostedService<IdentityEventsConsumer>();
builder.Services.AddHostedService<DeferredEventProcessor>();
builder.Services.AddHostedService<FinanceEventsConsumer>();
builder.Services.AddHostedService<NotificationDeliveryWorker>();

builder.Services.AddAtlasPayObservability();
builder.Services.AddSingleton<NotificationWorkerMetrics>();
const string serviceName = "notification-worker";
var tracing = builder.Configuration.GetSection("Telemetry:Tracing");
var enabled = tracing.GetValue<bool>("Enabled");
var ratio = tracing.GetValue("SamplingRatio", 1.0);
var endpoint = tracing["Endpoint"];

// Exception events can contain database values, URLs and other private data.
builder.Configuration["OTEL_SPAN_EVENT_COUNT_LIMIT"] = "0";
var telemetry = builder.Services
    .AddOpenTelemetry()
    .ConfigureResource(resource =>
        resource.AddService(serviceName))
    .WithMetrics(metrics =>
    {
        metrics.AddRuntimeInstrumentation();
        metrics.AddMeter(WorkerMetrics.MeterName, NotificationWorkerMetrics.MeterName);

        metrics.AddOtlpExporter(options =>
        {
            options.Protocol = OtlpExportProtocol.HttpProtobuf;

            options.Endpoint = new Uri(
                builder.Configuration["Telemetry:MetricsEndpoint"]!);
        });
    });

if (enabled)
{
    telemetry.WithTracing(traces => traces
        .AddHttpClientInstrumentation()
        .AddNpgsql()
        .AddProcessor(new TracePrivacyProcessor())
        .AddAtlasPayTracing(
            endpoint ?? throw new InvalidOperationException("Telemetry:Tracing:Endpoint is required."),
            ratio, OtlpExportProtocol.HttpProtobuf));
}

var host = builder.Build();

var destination = enabled ? new Uri(endpoint!) : null;
host.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Tracing").LogInformation(
    $"Tracing enabled={enabled} service={serviceName} sampler=ParentBased(TraceIdRatioBased({ratio})) " +
    $"protocol=http/protobuf destination={destination?.Host}:{destination?.Port}");
host.Run();
