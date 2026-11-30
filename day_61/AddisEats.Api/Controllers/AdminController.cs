using AddisEats.Api.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AddisEats.Api.Controllers;

/// <summary>Provides protected administrative status information.</summary>
[ApiController]
[Route("admin")]
[Tags("Admin")]
[Authorize]
public sealed class AdminController : ControllerBase
{
    /// <summary>Confirms the caller has a valid access token.</summary>
    /// <param name="cancellationToken">Token used to cancel request processing.</param>
    /// <response code="200">The authenticated admin status.</response>
    /// <response code="401">A valid access token is required.</response>
    [HttpGet]
    [ProducesResponseType(typeof(AdminStatusResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    public ActionResult<AdminStatusResponse> Get(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Ok(new AdminStatusResponse("Authenticated admin route", HttpContext.TraceIdentifier));
    }
}
