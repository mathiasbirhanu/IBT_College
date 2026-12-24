using System.Security.Claims;
using AddisEats.Api.Models;
using AddisEats.Api.Models.Notifications;
using AddisEats.Api.Notifications.Preferences;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AddisEats.Api.Controllers;

/// <summary>Reads and updates the signed-in account's notification preferences.</summary>
[ApiController]
[Route("api/v1/notifications")]
[Tags("Notifications")]
[Authorize(Roles = "Customer,Restaurant,Courier")]
public sealed class NotificationsController : ControllerBase
{
    private readonly INotificationPreferenceStore _preferenceStore;

    public NotificationsController(INotificationPreferenceStore preferenceStore)
    {
        _preferenceStore = preferenceStore;
    }

    /// <summary>Returns the caller's notification preferences.</summary>
    /// <param name="cancellationToken">Token used to cancel request processing.</param>
    /// <response code="200">The current preferences.</response>
    /// <response code="401">A valid access token is required.</response>
    /// <response code="500">An unexpected server error.</response>
    [HttpGet("preferences")]
    [ProducesResponseType(typeof(NotificationPreferencesResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    public ActionResult<NotificationPreferencesResponse> GetPreferences(
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!TryGetUserId(out var userId))
        {
            return ApiProblems.ToResult(HttpContext, ApiErrorCatalog.Unauthorized);
        }

        var preference = _preferenceStore.Get(userId);
        return Ok(new NotificationPreferencesResponse
        {
            PromotionalEmailOptIn = preference.PromotionalEmailOptIn,
            TransactionalNotificationsExempt = true
        });
    }

    /// <summary>Updates the caller's promotional-email opt-in. Transactional notifications are always delivered.</summary>
    /// <param name="request">The new promotional-email opt-in value.</param>
    /// <param name="cancellationToken">Token used to cancel request processing.</param>
    /// <response code="200">Preferences updated.</response>
    /// <response code="400">The request body is invalid.</response>
    /// <response code="401">A valid access token is required.</response>
    /// <response code="500">An unexpected server error.</response>
    [HttpPut("preferences")]
    [ProducesResponseType(typeof(NotificationPreferencesResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    public ActionResult<NotificationPreferencesResponse> UpdatePreferences(
        [FromBody] UpdateNotificationPreferencesRequest request,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!TryGetUserId(out var userId))
        {
            return ApiProblems.ToResult(HttpContext, ApiErrorCatalog.Unauthorized);
        }

        var preference = _preferenceStore.Update(userId, request.PromotionalEmailOptIn!.Value);
        return Ok(new NotificationPreferencesResponse
        {
            PromotionalEmailOptIn = preference.PromotionalEmailOptIn,
            TransactionalNotificationsExempt = true
        });
    }

    private bool TryGetUserId(out Guid userId) =>
        Guid.TryParse(User.FindFirstValue("sub"), out userId);
}
