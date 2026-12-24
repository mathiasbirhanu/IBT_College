namespace AddisEats.Api.Models.Complaints;

/// <summary>
/// Classification pipeline status recorded on a stored complaint. These are
/// internal routing/observability values, not HTTP error responses.
/// </summary>
public static class ComplaintClassificationStatus
{
    public const string AiDisabled = "COMPLAINT_AI_DISABLED";
    public const string AiTimeout = "COMPLAINT_AI_TIMEOUT";
    public const string AiProviderError = "COMPLAINT_AI_PROVIDER_ERROR";
    public const string AiInvalidResponse = "COMPLAINT_AI_INVALID_RESPONSE";
    public const string AiCoercedToOther = "COMPLAINT_AI_COERCED_TO_OTHER";
}
