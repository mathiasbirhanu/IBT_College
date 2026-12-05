namespace AddisEats.Api.Models;

internal sealed record Restaurant(
    int Id,
    string Name,
    string Area,
    bool IsAcceptingOrders);
