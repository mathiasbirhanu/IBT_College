using AddisEats.Api.Models;
using AddisEats.Api.Models.Complaints;

namespace AddisEats.Api.Services.ComplaintServices;

public sealed class FakeAiClient : IAiClient
{
    public Task<Result<Classification>> ClassifyComplaintAsync(
        string scrubbedComplaintText,
        CancellationToken cancellationToken = default)
    {
        var classification = new Classification(
            Category: ComplaintCategory.Other,
            Confidence: 0.50,
            Summary: "Classified by fake AI client.",
            PromptTokens: 0,
            CompletionTokens: 0,
            TotalTokens: 0,
            WasCoerced: false);

        return Task.FromResult(Result<Classification>.Success(classification));
    }
}
