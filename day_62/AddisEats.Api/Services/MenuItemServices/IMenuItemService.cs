using AddisEats.Api.Models;

namespace AddisEats.Api.Services.MenuItemServices;

public interface IMenuItemService
{
    IReadOnlyList<MenuItemResponse> GetAll(string? category, CancellationToken cancellationToken);
    MenuItemResponse? GetById(int id, CancellationToken cancellationToken);
    MenuItemResponse? Update(int id, UpdateMenuItemRequest request, CancellationToken cancellationToken);
}