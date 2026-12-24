using System.Collections.Concurrent;
using AddisEats.Api.Data;
using AddisEats.Api.Models;
using AddisEats.Api.Notifications.Events;
using AddisEats.Api.Services;
using AddisEats.Api.Services.RestaurantServices;

namespace AddisEats.Api.Services.MenuItemServices;

public sealed class MenuItemService : IMenuItemService
{
    private readonly ILogger<MenuItemService> _logger;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly RestaurantStore _restaurantStore;
    private readonly IDomainEventPublisher _domainEventPublisher;
    private readonly ConcurrentDictionary<int, MenuItem> _menuItems = CreateSeedItems();
    private int _nextMenuItemId = MenuItemSeedData.All.Max(item => item.Id);

    public MenuItemService(
        ILogger<MenuItemService> logger,
        IHttpContextAccessor httpContextAccessor,
        RestaurantStore restaurantStore,
        IDomainEventPublisher domainEventPublisher)
    {
        _logger = logger;
        _httpContextAccessor = httpContextAccessor;
        _restaurantStore = restaurantStore;
        _domainEventPublisher = domainEventPublisher;
    }

    private static ConcurrentDictionary<int, MenuItem> CreateSeedItems()
    {
        var items = new ConcurrentDictionary<int, MenuItem>();
        foreach (var seed in MenuItemSeedData.All)
        {
            items[seed.Id] = seed;
        }

        return items;
    }

    public CollectionResponse<MenuItemResponse> GetAll(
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

        var filtered = items.ToArray();
        var total = filtered.Length;
        const int limit = 50;
        var responses = filtered.Take(limit).Select(ToResponse).ToArray();
        var totalPages = total == 0 ? 0 : (int)Math.Ceiling(total / (double)limit);
        _logger.LogDebug(
            "Returned {MenuItemCount} of {MenuItemTotal} menu items (CorrelationId: {CorrelationId})",
            responses.Length,
            total,
            ServiceCorrelation.GetId(_httpContextAccessor));

        return new CollectionResponse<MenuItemResponse>
        {
            Items = responses,
            Page = 1,
            Limit = limit,
            Total = total,
            TotalPages = totalPages
        };
    }

    public Result<CollectionResponse<MenuItemResponse>> GetByRestaurant(
        int restaurantId,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_restaurantStore.Find(restaurantId) is null)
        {
            return Result<CollectionResponse<MenuItemResponse>>.Failure(
                ApiErrorCatalog.RestaurantNotFound);
        }

        var filtered = _menuItems.Values
            .Where(item => item.RestaurantId == restaurantId)
            .OrderBy(item => item.Id)
            .ToArray();
        var total = filtered.Length;
        const int limit = 50;
        var responses = filtered.Take(limit).Select(ToResponse).ToArray();
        var totalPages = total == 0 ? 0 : (int)Math.Ceiling(total / (double)limit);

        return Result<CollectionResponse<MenuItemResponse>>.Success(
            new CollectionResponse<MenuItemResponse>
            {
                Items = responses,
                Page = 1,
                Limit = limit,
                Total = total,
                TotalPages = totalPages
            });
    }

    public Result<MenuItemResponse> GetById(int id, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var found = _menuItems.TryGetValue(id, out var menuItem);
        _logger.LogDebug(
            "Menu item lookup completed with {MenuItemFound} (CorrelationId: {CorrelationId})",
            found,
            ServiceCorrelation.GetId(_httpContextAccessor));

        return found && menuItem is not null
            ? Result<MenuItemResponse>.Success(ToResponse(menuItem))
            : Result<MenuItemResponse>.Failure(ApiErrorCatalog.MenuItemNotFound);
    }

    public Result<MenuItemResponse> Create(
        CreateMenuItemRequest request,
        int restaurantId,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_restaurantStore.Find(restaurantId) is null)
        {
            return Result<MenuItemResponse>.Failure(ApiErrorCatalog.RestaurantNotFound);
        }

        var menuItem = new MenuItem
        {
            Id = Interlocked.Increment(ref _nextMenuItemId),
            RestaurantId = restaurantId,
            Name = request.Name.Trim(),
            Category = request.Category.Trim(),
            Description = request.Description.Trim(),
            Price = request.PriceEtb
        };

        if (!_menuItems.TryAdd(menuItem.Id, menuItem))
        {
            throw new InvalidOperationException("Menu item identifier collision.");
        }

        _logger.LogInformation(
            "Created menu item {MenuItemId} in restaurant {RestaurantId} (CorrelationId: {CorrelationId})",
            menuItem.Id,
            restaurantId,
            ServiceCorrelation.GetId(_httpContextAccessor));

        return Result<MenuItemResponse>.Success(ToResponse(menuItem));
    }

    public Result<MenuItemPhotoInfo> GetPhoto(int id, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return _menuItems.TryGetValue(id, out var menuItem) &&
               menuItem.PhotoStoredFileName is { } storedFileName &&
               menuItem.PhotoOriginalFileName is { } originalFileName
            ? Result<MenuItemPhotoInfo>.Success(
                new MenuItemPhotoInfo(storedFileName, originalFileName))
            : Result<MenuItemPhotoInfo>.Failure(ApiErrorCatalog.MenuItemPhotoNotFound);
    }

    public Result<MenuItemPhotoInfo?> ReplacePhoto(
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
                return Result<MenuItemPhotoInfo?>.Success(previous);
            }
        }

        return Result<MenuItemPhotoInfo?>.Failure(ApiErrorCatalog.MenuItemNotFound);
    }

    public async Task<Result<MenuItemResponse>> Update(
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

            var restaurant = _restaurantStore.Find(menuItem.RestaurantId);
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

            return Result<MenuItemResponse>.Success(ToResponse(replacement));
        }

        return Result<MenuItemResponse>.Failure(ApiErrorCatalog.MenuItemNotFound);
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
