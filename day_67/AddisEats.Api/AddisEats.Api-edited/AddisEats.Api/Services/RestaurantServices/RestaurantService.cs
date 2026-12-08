using AddisEats.Api.Models;
using AddisEats.Api.Services;

namespace AddisEats.Api.Services.RestaurantServices;

public sealed class RestaurantService : IRestaurantService
{
    private readonly ILogger<RestaurantService> _logger;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly Restaurant[] _restaurants =
    [
        new Restaurant(1, "Bole Injera House", "Bole Medhanialem", true),
        new Restaurant(2, "Piassa Habesha Kitchen", "Piassa", false)
    ];

    public RestaurantService(
        ILogger<RestaurantService> logger,
        IHttpContextAccessor httpContextAccessor)
    {
        _logger = logger;
        _httpContextAccessor = httpContextAccessor;
    }

    public IReadOnlyList<RestaurantResponse> GetAll(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var responses = _restaurants.Take(50).Select(ToResponse).ToArray();

        _logger.LogDebug(
            "Returned {RestaurantCount} restaurants (CorrelationId: {CorrelationId})",
            responses.Length,
            ServiceCorrelation.GetId(_httpContextAccessor));

        return responses;
    }

    public RestaurantResponse? GetById(int id, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var restaurant = _restaurants.FirstOrDefault(candidate => candidate.Id == id);

        _logger.LogDebug(
            "Restaurant lookup completed with {RestaurantFound} (CorrelationId: {CorrelationId})",
            restaurant is not null,
            ServiceCorrelation.GetId(_httpContextAccessor));

        return restaurant is null ? null : ToResponse(restaurant);
    }

    private static RestaurantResponse ToResponse(Restaurant restaurant) =>
        new()
        {
            Id = restaurant.Id,
            Name = restaurant.Name,
            Area = restaurant.Area,
            IsAcceptingOrders = restaurant.IsAcceptingOrders
        };
}
