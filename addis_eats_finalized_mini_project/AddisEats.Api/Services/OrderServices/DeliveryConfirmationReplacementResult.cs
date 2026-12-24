using AddisEats.Api.Models;

namespace AddisEats.Api.Services.OrderServices;

public sealed record DeliveryConfirmationReplacementResult(DeliveryConfirmationInfo? Previous);
