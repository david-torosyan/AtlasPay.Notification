using AtlasPay.Notification.Api.Contracts.AccountNotificationPreferences;
using AtlasPay.Notification.Application.Abstractions.Persistence;
using AtlasPay.Notification.Application.Features.AccountNotificationPreferences.Commands;
using AtlasPay.Notification.Application.Features.AccountNotificationPreferences.Queries;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace AtlasPay.Notification.Api.Controllers;

[Authorize]
[ApiController]
[Route("api/account-notification-preferences")]
public sealed class AccountNotificationPreferencesController : ControllerBase
{
    [HttpPut]
    public async Task<IActionResult> SetAsync(
        [FromBody] SetAccountNotificationPreferenceRequest request,
        [FromServices] SetAccountNotificationPreferenceHandler handler,
        [FromServices] ICustomerUserMappingReadRepository customerUserRepository,
        CancellationToken ct)
    {
        if (!await CanAccessUserAsync(
                request.UserId,
                customerUserRepository,
                ct))
            return Forbid();

        var command = new SetAccountNotificationPreferenceCommand(
            request.UserId,
            request.AccountId,
            request.NotificationType,
            request.Channel,
            request.Enabled);

        await handler.HandleAsync(command, ct);

        return NoContent();
    }

    [HttpGet("{userId:guid}")]
    public async Task<IActionResult> GetAsync(
        Guid userId,
        [FromServices] GetAccountNotificationPreferencesHandler handler,
        [FromServices] ICustomerUserMappingReadRepository customerUserRepository,
        CancellationToken ct)
    {
        if (!await CanAccessUserAsync(userId, customerUserRepository, ct))
            return Forbid();

        var query = new GetAccountNotificationPreferencesQuery(userId);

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
