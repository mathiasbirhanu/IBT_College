using AddisEats.Api.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AddisEats.Api.Controllers;

/// <summary>Provides protected restaurant administration status information.</summary>
[ApiController]
[Route("api/v1/admin-statuses")]
[Tags("Admin")]
[Authorize(Roles = "Restaurant")]
public sealed class AdminController : ControllerBase
{
    /// <summary>Confirms the caller has a Restaurant role.</summary>
    /// <param name="cancellationToken">Token used to cancel request processing.</param>
    /// <response code="200">The authenticated admin status.</response>
    /// <response code="401">A valid access token is required.</response>
    /// <response code="403">Only a provisioned restaurant account may access this route.</response>
    [HttpGet("current")]
    [ProducesResponseType(typeof(AdminStatusResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    public ActionResult<AdminStatusResponse> Get(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Ok(new AdminStatusResponse("Authenticated restaurant route", HttpContext.TraceIdentifier));
    }
}
