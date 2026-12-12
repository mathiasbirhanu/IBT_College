using System.Collections.Concurrent;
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
    private readonly ConcurrentDictionary<int, MenuItem> _menuItems = CreateSeedItems();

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

    private static ConcurrentDictionary<int, MenuItem> CreateSeedItems()
    {
        var items = new ConcurrentDictionary<int, MenuItem>();
        MenuItem[] seeds =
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
        foreach (var item in seeds)
        {
            items[item.Id] = item;
        }

        return items;
    }

    public IReadOnlyList<MenuItemResponse> GetAll(
        string? category,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        IEnumerable<MenuItem> items = _menuItems.Values.OrderBy(item => item.Id);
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
        var found = _menuItems.TryGetValue(id, out var menuItem);
        _logger.LogDebug(
            "Menu item lookup completed with {MenuItemFound} (CorrelationId: {CorrelationId})",
            found,
            ServiceCorrelation.GetId(_httpContextAccessor));

        return found && menuItem is not null ? ToResponse(menuItem) : null;
    }

    public MenuItemPhotoInfo? GetPhoto(int id, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return _menuItems.TryGetValue(id, out var menuItem) &&
               menuItem.PhotoStoredFileName is { } storedFileName &&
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
        while (_menuItems.TryGetValue(id, out var menuItem))
        {
            var previous = menuItem.PhotoStoredFileName is { } previousStored &&
                           menuItem.PhotoOriginalFileName is { } previousOriginal
                ? new MenuItemPhotoInfo(previousStored, previousOriginal)
                : null;
            var replacement = menuItem with
            {
                PhotoStoredFileName = storedFileName,
                PhotoOriginalFileName = originalFileName
            };
            if (_menuItems.TryUpdate(id, replacement, menuItem))
            {
                return previous;
            }
        }

        return null;
    }

    public async Task<MenuItemResponse?> Update(
        int id,
        UpdateMenuItemRequest request,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        while (_menuItems.TryGetValue(id, out var menuItem))
        {
            var replacement = menuItem with
            {
                Name = request.Name,
                Category = request.Category,
                Description = request.Description
            };
            if (!_menuItems.TryUpdate(id, replacement, menuItem))
            {
                continue;
            }

            var restaurant = _restaurantService.GetById(menuItem.RestaurantId, cancellationToken);
            // CancellationToken.None on purpose: the event outlives the request.
            await _domainEventPublisher.PublishAsync(
                new MenuItemUpdatedEvent(
                    replacement.Id,
                    replacement.RestaurantId,
                    restaurant?.Name ?? string.Empty,
                    replacement.Name,
                    replacement.Category,
                    replacement.Description,
                    replacement.Price,
                    DateTimeOffset.UtcNow),
                CancellationToken.None);

            return ToResponse(replacement);
        }

        return null;
    }

    /// <summary>Stored file names currently referenced as public menu photos.</summary>
    public IReadOnlyCollection<string> GetReferencedPhotoFileNames() =>
        _menuItems.Values
            .Where(item => item.PhotoStoredFileName is not null)
            .Select(item => item.PhotoStoredFileName!)
            .ToArray();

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
