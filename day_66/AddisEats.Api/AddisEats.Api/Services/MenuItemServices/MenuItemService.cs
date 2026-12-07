using AddisEats.Api.Models;
using AddisEats.Api.Notifications.Events;
using AddisEats.Api.Services;
using AddisEats.Api.Services.RestaurantServices;

namespace AddisEats.Api.Services.MenuItemServices;

public sealed class MenuItemService : IMenuItemService
{
    private readonly ILogger<MenuItemService> _logger;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IRestaurantService _restaurantService;
    private readonly IDomainEventPublisher _domainEventPublisher;
    private readonly MenuItem[] _menuItems =
    [
        new MenuItem
        {
            Id = 1,
            RestaurantId = 1,
            Name = "Doro Wat with Injera",
            Category = "Ethiopian",
            Description = "Slow-cooked chicken stew served with injera.",
            Price = 850m
        },
        new MenuItem
        {
            Id = 2,
            RestaurantId = 1,
            Name = "Beyaynetu",
            Category = "Vegetarian",
            Description = "A colorful selection of Ethiopian lentil and vegetable stews with injera.",
            Price = 560m
        },
        new MenuItem
        {
            Id = 3,
            RestaurantId = 1,
            Name = "Kitfo",
            Category = "Ethiopian",
            Description = "Seasoned minced beef served with ayib and greens.",
            Price = 1050m
        }
    ];

    public MenuItemService(
        ILogger<MenuItemService> logger,
        IHttpContextAccessor httpContextAccessor,
        IRestaurantService restaurantService,
        IDomainEventPublisher domainEventPublisher)
    {
        _logger = logger;
        _httpContextAccessor = httpContextAccessor;
        _restaurantService = restaurantService;
        _domainEventPublisher = domainEventPublisher;
    }

    public IReadOnlyList<MenuItemResponse> GetAll(
        string? category,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        IEnumerable<MenuItem> items = _menuItems;
        if (!string.IsNullOrWhiteSpace(category))
        {
            items = items.Where(item =>
                item.Category.Contains(category, StringComparison.OrdinalIgnoreCase));
        }

        var responses = items.Take(50).Select(ToResponse).ToArray();
        _logger.LogDebug(
            "Returned {MenuItemCount} menu items (CorrelationId: {CorrelationId})",
            responses.Length,
            ServiceCorrelation.GetId(_httpContextAccessor));

        return responses;
    }

    public MenuItemResponse? GetById(int id, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var menuItem = _menuItems.FirstOrDefault(item => item.Id == id);
        _logger.LogDebug(
            "Menu item lookup completed with {MenuItemFound} (CorrelationId: {CorrelationId})",
            menuItem is not null,
            ServiceCorrelation.GetId(_httpContextAccessor));

        return menuItem is null ? null : ToResponse(menuItem);
    }

    public MenuItemPhotoInfo? GetPhoto(int id, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var menuItem = _menuItems.FirstOrDefault(item => item.Id == id);
        return menuItem?.PhotoStoredFileName is { } storedFileName &&
               menuItem.PhotoOriginalFileName is { } originalFileName
            ? new MenuItemPhotoInfo(storedFileName, originalFileName)
            : null;
    }

    public MenuItemPhotoInfo? ReplacePhoto(
        int id,
        string storedFileName,
        string originalFileName,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var menuItem = _menuItems.FirstOrDefault(item => item.Id == id);
        if (menuItem is null)
        {
            return null;
        }

        var previous = GetPhoto(id, cancellationToken);
        menuItem.PhotoStoredFileName = storedFileName;
        menuItem.PhotoOriginalFileName = originalFileName;
        return previous;
    }

    public MenuItemResponse? Update(
        int id,
        UpdateMenuItemRequest request,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var menuItem = _menuItems.FirstOrDefault(item => item.Id == id);
        if (menuItem is null)
        {
            return null;
        }

        menuItem.Name = request.Name;
        menuItem.Category = request.Category;
        menuItem.Description = request.Description;

        var restaurant = _restaurantService.GetById(menuItem.RestaurantId, cancellationToken);
        _domainEventPublisher.Publish(new MenuItemUpdatedEvent(
            menuItem.Id,
            menuItem.RestaurantId,
            restaurant?.Name ?? string.Empty,
            menuItem.Name,
            menuItem.Category,
            menuItem.Description,
            menuItem.Price,
            DateTimeOffset.UtcNow));

        return ToResponse(menuItem);
    }

    private static MenuItemResponse ToResponse(MenuItem menuItem) =>
        new()
        {
            Id = menuItem.Id,
            RestaurantId = menuItem.RestaurantId,
            Name = menuItem.Name,
            Category = menuItem.Category,
            Description = menuItem.Description,
            Price = menuItem.Price
        };
}
