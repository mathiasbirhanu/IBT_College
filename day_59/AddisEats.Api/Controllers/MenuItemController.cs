using Microsoft.AspNetCore.Mvc;
using AddisEats.Api.Models;
using AddisEats.Api.Services.MenuItemServices;
namespace AddisEats.Api.Controllers;

[ApiController]
[Route("api/v1/menu-items")]
[Produces("application/json")]
public sealed class MenuItemController : ControllerBase
{
    private readonly IMenuItemService _menuItemService;

    public MenuItemController(IMenuItemService menuItemService)
    {
        _menuItemService = menuItemService;
    }

    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<MenuItemResponse>), StatusCodes.Status200OK)]
    public ActionResult<IReadOnlyList<MenuItemResponse>> GetAll(
        [FromQuery] string? category,
        CancellationToken cancellationToken)
    {
        var result = _menuItemService.GetAll(category, cancellationToken);
        return Ok(result);
    }

    [HttpGet("{id}")]
    [ProducesResponseType(typeof(MenuItemResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public ActionResult<MenuItemResponse> GetById(
        [FromRoute] int id,
        CancellationToken cancellationToken)
    {
        var result = _menuItemService.GetById(id, cancellationToken);

        if (result == null)
        {
            return NotFound();
        }

        return Ok(result);
    }
}