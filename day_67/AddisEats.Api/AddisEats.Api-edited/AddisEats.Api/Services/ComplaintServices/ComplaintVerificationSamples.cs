using AddisEats.Api.Models.Complaints;

namespace AddisEats.Api.Services.ComplaintServices;

/// <summary>
/// Hand-crafted malformed responses and PII scrubbing verification checks for Week 14 Capstone.
/// </summary>
public static class ComplaintVerificationSamples
{
    public static IReadOnlyList<(string CaseName, string RawOutput, ComplaintCategory ExpectedCategory)> BadResponseCases =>
    [
        (
            "CodeFence",
            """
            ```json
            {"category":"MissingItem","confidence":0.91,"summary":"Missing injera pack."}
            ```
            """,
            ComplaintCategory.Other
        ),
        (
            "ProsePreamble",
            """Here is the classification: {"category":"LateDelivery","confidence":0.87,"summary":"Delivered 45 minutes late."}""",
            ComplaintCategory.Other
        ),
        (
            "InventedCategory",
            """{"category":"CourierAttitude","confidence":0.94,"summary":"Courier was rude."}""",
            ComplaintCategory.Other
        ),
        (
            "OutOfRangeConfidence",
            """{"category":"BillingIssue","confidence":1.5,"summary":"Double charged on telebirr."}""",
            ComplaintCategory.Other
        )
    ];

    public static void VerifyAll()
    {
        foreach (var (caseName, rawOutput, expectedCategory) in BadResponseCases)
        {
            var result = ComplaintClassificationValidator.ValidateAndCoerce(rawOutput);
            if (!result.IsSuccess || result.Value is null || result.Value.Category != expectedCategory || !result.Value.WasCoerced)
            {
                throw new InvalidOperationException($"Bad response case '{caseName}' was not coerced to {expectedCategory}.");
            }
        }

        const string sampleWithPhone = "Order spilled; call me on +251-911-234-567 or email customer@example.com.";
        var scrubbed = PiiScrubber.ScrubPersonalData(sampleWithPhone);
        if (scrubbed.Contains("911-234-567", StringComparison.Ordinal) ||
            scrubbed.Contains("customer@example.com", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("PII scrubber failed to remove personal contact information.");
        }
    }
}
