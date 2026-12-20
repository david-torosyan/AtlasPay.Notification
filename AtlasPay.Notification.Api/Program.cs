using Npgsql;
using OpenTelemetry.Trace;
using AtlasPay.Observability.Tracing;
using AtlasPay.Notification.Infrastructure.Observability;
using AtlasPay.Notification.Application.Features.NotificationChannels.Commands;
using AtlasPay.Observability;
using AtlasPay.Observability.Metrics;
using AtlasPay.Notification.Application.Features.AccountNotificationPreferences.Commands;
using AtlasPay.Notification.Application.Features.AccountNotificationPreferences.Queries;
using AtlasPay.Notification.Application.Features.NotificationChannels.Queries;
using AtlasPay.Notification.Application.Features.NotificationPreferences.Commands;
using AtlasPay.Notification.Infrastructure;
using AtlasPay.Security.Authentication;
using Microsoft.EntityFrameworkCore;
using OpenTelemetry.Exporter;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;

var builder = WebApplication.CreateBuilder(args);
builder.Logging.AddAtlasPayLogging();
builder.Services.AddHealthChecks();

builder.Services.AddControllers();

builder.Services.AddInfrastructure(
    builder.Configuration);

builder.Services.AddScoped<SetNotificationPreferenceHandler>();
builder.Services.AddScoped<SetAccountNotificationPreferenceHandler>();
builder.Services.AddScoped<SetNotificationChannelStatusHandler>();
builder.Services.AddScoped<GetNotificationChannelsHandler>();
builder.Services.AddScoped<GetNotificationPreferencesHandler>();
builder.Services.AddScoped<GetAccountNotificationPreferencesHandler>();

builder.Services.AddHttpContextAccessor();
builder.Services.AddAtlasPayJwtAuthentication(builder.Configuration);
builder.Services.AddAuthorizationBuilder()
    .AddPolicy("NotificationPolicy", policy =>
    {
        policy.RequireAuthenticatedUser();
        policy.RequireClaim("customer_id");
    });

builder.Services.AddAtlasPayObservability();
const string serviceName = "notification-api";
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
        metrics.AddAspNetCoreInstrumentation();
        metrics.AddRuntimeInstrumentation();
        metrics.AddMeter(Metrics.MeterName);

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
        .AddAspNetCoreInstrumentation(options =>
        {
            options.Filter = context =>
                !context.Request.Path.StartsWithSegments("/health") &&
                !context.Request.Path.StartsWithSegments("/metrics") &&
                !context.Request.Path.StartsWithSegments("/openapi");
        })
        .AddHttpClientInstrumentation()
        .AddNpgsql()
        .AddProcessor(new TracePrivacyProcessor())
        .AddAtlasPayTracing(
            endpoint ?? throw new InvalidOperationException("Telemetry:Tracing:Endpoint is required."),
            ratio, OtlpExportProtocol.HttpProtobuf));
}

var app = builder.Build();

var destination = enabled ? new Uri(endpoint!) : null;
app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Tracing").LogInformation(
    $"Tracing enabled={enabled} service={serviceName} sampler=ParentBased(TraceIdRatioBased({ratio})) " +
    $"protocol=http/protobuf destination={destination?.Host}:{destination?.Port}");

// Apply any pending EF Core migrations on every startup (retry while the DB is coming up).
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AtlasPay.Notification.Infrastructure.Persistence.NotificationDbContext>();
    for (var attempt = 1; ; attempt++)
    {
        try
        {
            await db.Database.MigrateAsync();
            break;
        }
        catch (Exception ex) when (attempt < 10)
        {
            app.Logger.LogWarning(ex, "Notification migration attempt {Attempt} failed; retrying in 5s", attempt);
            await Task.Delay(TimeSpan.FromSeconds(5));
        }
    }
}

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHealthChecks("/health");
app.UseHttpsRedirection();

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

app.Run();
