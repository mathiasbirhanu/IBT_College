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
    Task<MenuItemResponse?> Update(int id, UpdateMenuItemRequest request, CancellationToken cancellationToken);

    /// <summary>Stored file names currently referenced as public menu photos; consumed by the orphaned-file sweeper.</summary>
    IReadOnlyCollection<string> GetReferencedPhotoFileNames();
}
