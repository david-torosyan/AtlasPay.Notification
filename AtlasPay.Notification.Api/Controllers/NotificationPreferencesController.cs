
using AtlasPay.Notification.Api.Contracts.NotificationPreferences;
using AtlasPay.Notification.Application.Abstractions.Persistence;
using AtlasPay.Notification.Application.Features.NotificationPreferences.Commands;
using AtlasPay.Notification.Application.Features.NotificationPreferences.Queries;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace AtlasPay.Notification.Api.Controllers;

[Authorize]
[ApiController]
[Route("api/notification-preferences")]
public sealed class NotificationPreferencesController : ControllerBase
{
    [Authorize]
    [HttpPut]
    public async Task<IActionResult> SetPreference(
        [FromBody] SetNotificationPreferenceRequest request,
        [FromServices] SetNotificationPreferenceHandler handler,
        [FromServices] ICustomerUserMappingReadRepository customerUserRepository,
        CancellationToken cancellationToken)
    {
        if (!await CanAccessUserAsync(
                request.UserId,
                customerUserRepository,
                cancellationToken))
            return Forbid();

        var command = new SetNotificationPreferenceCommand(
            request.UserId,
            request.NotificationType,
            request.Channel,
            request.Enabled);

        await handler.HandleAsync(command, cancellationToken);

        return NoContent();
    }

    [Authorize]
    [HttpGet("{userId:guid}")]
    public async Task<ActionResult<List<NotificationPreferenceDto>>> GetByUserId(
        Guid userId,
        [FromServices] GetNotificationPreferencesHandler handler,
        [FromServices] ICustomerUserMappingReadRepository customerUserRepository,
        CancellationToken ct)
    {
        if (!await CanAccessUserAsync(userId, customerUserRepository, ct))
            return Forbid();

        var query = new GetNotificationPreferencesQuery(userId);

        var preferences = await handler.HandleAsync(query, ct);

        return Ok(preferences);
    }

    private async Task<bool> CanAccessUserAsync(
        Guid userId,
        ICustomerUserMappingReadRepository customerUserRepository,
        CancellationToken ct)
    {
        if (User.IsInRole("notifications.manage"))
            return true;

        var customerIdClaim = User.FindFirstValue("customer_id");

        if (!Guid.TryParse(customerIdClaim, out var customerId)
            || customerId == Guid.Empty)
        {
            return false;
        }

        var mappedUserId = await customerUserRepository.GetUserIdAsync(
            customerId,
            ct);

        return mappedUserId == userId;
    }
}
