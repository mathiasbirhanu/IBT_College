namespace AddisEats.Api.Models.Complaints;

public enum ComplaintCategory
{
    DamagedItem,
    MissingItem,
    LateDelivery,
    WrongItem,
    BillingIssue,
    Other
}

public sealed record Classification(
    ComplaintCategory Category,
    double Confidence,
    string Summary,
    int PromptTokens,
    int CompletionTokens,
    int TotalTokens,
    bool WasCoerced = false
);

public sealed record CreateComplaintRequest(string Text);

public sealed record ComplaintResponse(
    Guid Id,
    int OrderId,
    string Status,
    DateTimeOffset CreatedAt
);

public sealed record OrderComplaintRecord(
    Guid Id,
    int OrderId,
    Guid CustomerUserId,
    string RawText,
    DateTimeOffset CreatedAt,
    string RoutingQueue,
    ComplaintCategory? Category,
    double? Confidence,
    string? Summary,
    string? ClassificationStatusCode
);
