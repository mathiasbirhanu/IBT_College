using AddisEats.Api.Models;

namespace AddisEats.Api.Services.MenuItemServices;

public interface IMenuItemService
{
    IReadOnlyList<MenuItemResponse> GetAll(string? category, CancellationToken cancellationToken);
    MenuItemResponse? GetById(int id, CancellationToken cancellationToken);
    MenuItemPhotoInfo? GetPhoto(int id, CancellationToken cancellationToken);
    MenuItemPhotoInfo? ReplacePhoto(
        int id,
        string storedFileName,
        string originalFileName,
        CancellationToken cancellationToken);
    MenuItemResponse? Update(int id, UpdateMenuItemRequest request, CancellationToken cancellationToken);
}