using AddisEats.Api.Models;
using AddisEats.Api.Services;
using AddisEats.Api.Services.MenuItemServices;

namespace AddisEats.Api.Services.RestaurantServices;

/// <summary>
/// Scoped restaurant service. Reads the process-wide restaurant catalogue and
/// maps each <see cref="Restaurant"/> entity to a <see cref="RestaurantDto"/>
/// through a dedicated mapping method.
/// </summary>
public sealed class RestaurantService : IRestaurantService
{
    private const int MaxLimit = 50;

    private readonly ILogger<RestaurantService> _logger;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly RestaurantStore _restaurantStore;
    private readonly IMenuItemService _menuItemService;

    public RestaurantService(
        ILogger<RestaurantService> logger,
        IHttpContextAccessor httpContextAccessor,
        RestaurantStore restaurantStore,
        IMenuItemService menuItemService)
    {
        _logger = logger;
        _httpContextAccessor = httpContextAccessor;
        _restaurantStore = restaurantStore;
        _menuItemService = menuItemService;
    }

    public CollectionResponse<RestaurantDto> GetAll(
        RestaurantQuery query,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        query ??= new RestaurantQuery();

        IEnumerable<Restaurant> filtered = _restaurantStore.All;

        if (!string.IsNullOrWhiteSpace(query.Area))
        {
            var area = query.Area.Trim();
            filtered = filtered.Where(restaurant =>
                restaurant.Area.Contains(area, StringComparison.OrdinalIgnoreCase));
        }

        var areas = query.Areas?
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .SelectMany(value => value.Split(
                ',',
                StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .ToArray();
        if (areas is { Length: > 0 })
        {
            filtered = filtered.Where(restaurant =>
                areas.Any(area =>
                    restaurant.Area.Contains(area, StringComparison.OrdinalIgnoreCase)));
        }

        if (query.MaxFeeEtb is decimal maxFee)
        {
            filtered = filtered.Where(restaurant => restaurant.DeliveryFeeEtb <= maxFee);
        }

        var ordered = filtered.OrderBy(restaurant => restaurant.Id).ToArray();
        var page = Math.Max(1, query.Page ?? 1);
        var limit = Math.Clamp(query.Limit ?? 20, 1, MaxLimit);
        var total = ordered.Length;
        var items = ordered
            .Skip((page - 1) * limit)
            .Take(limit)
            .Select(restaurant => ToDto(restaurant))
            .ToArray();
        var totalPages = total == 0 ? 0 : (int)Math.Ceiling(total / (double)limit);

        _logger.LogDebug(
            "Returned {RestaurantCount} of {RestaurantTotal} restaurants (Page: {Page}, Limit: {Limit}, CorrelationId: {CorrelationId})",
            items.Length,
            total,
            page,
            limit,
            ServiceCorrelation.GetId(_httpContextAccessor));

        return new CollectionResponse<RestaurantDto>
        {
            Items = items,
            Page = page,
            Limit = limit,
            Total = total,
            TotalPages = totalPages
        };
    }

    public Result<RestaurantDto> GetById(int id, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var restaurant = _restaurantStore.Find(id);

        _logger.LogDebug(
            "Restaurant lookup completed with {RestaurantFound} (CorrelationId: {CorrelationId})",
            restaurant is not null,
            ServiceCorrelation.GetId(_httpContextAccessor));

        if (restaurant is null)
        {
            return Result<RestaurantDto>.Failure(ApiErrorCatalog.RestaurantNotFound);
        }

        var menu = _menuItemService.GetByRestaurant(id, cancellationToken);
        var menuItems = menu.IsSuccess ? menu.Value!.Items : [];
        return Result<RestaurantDto>.Success(ToDto(restaurant, menuItems));
    }

    /// <summary>Maps the internal entity to its public DTO.</summary>
    private static RestaurantDto ToDto(
        Restaurant restaurant,
        IReadOnlyList<MenuItemResponse>? menu = null) =>
        new()
        {
            Id = restaurant.Id,
            Name = restaurant.Name,
            Area = restaurant.Area,
            IsAcceptingOrders = restaurant.IsAcceptingOrders,
            Menu = menu
        };
}
