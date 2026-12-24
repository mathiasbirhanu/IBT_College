using AddisEats.Api.Models;

namespace AddisEats.Api.Services.MenuItemServices;

public interface IMenuItemService
{
    CollectionResponse<MenuItemResponse> GetAll(string? category, CancellationToken cancellationToken);
    Result<CollectionResponse<MenuItemResponse>> GetByRestaurant(
        int restaurantId,
        CancellationToken cancellationToken);
    Result<MenuItemResponse> GetById(int id, CancellationToken cancellationToken);
    Result<MenuItemResponse> Create(
        CreateMenuItemRequest request,
        int restaurantId,
        CancellationToken cancellationToken);
    Result<MenuItemPhotoInfo> GetPhoto(int id, CancellationToken cancellationToken);
    Result<MenuItemPhotoInfo?> ReplacePhoto(
        int id,
        string storedFileName,
        string originalFileName,
        CancellationToken cancellationToken);
    Task<Result<MenuItemResponse>> Update(
        int id,
        UpdateMenuItemRequest request,
        CancellationToken cancellationToken);

    /// <summary>Stored file names currently referenced as public menu photos; consumed by the orphaned-file sweeper.</summary>
    IReadOnlyCollection<string> GetReferencedPhotoFileNames();
}
