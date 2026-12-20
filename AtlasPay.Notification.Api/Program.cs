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
builder.Services
    .AddOpenTelemetry()
    .ConfigureResource(resource =>
        resource.AddService("atlaspay-notification-api"))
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

var app = builder.Build();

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
