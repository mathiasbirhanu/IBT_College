using System.Text.Json;
using AddisEats.Api.Models;
using AddisEats.Api.Models.Complaints;

namespace AddisEats.Api.Services.ComplaintServices;

public static class ComplaintClassificationValidator
{
    private const string CoercedSummary = "Unusable classification output coerced to Other.";

    public static Result<Classification> ValidateAndCoerce(
        string rawModelOutput,
        int promptTokens = 0,
        int completionTokens = 0,
        int totalTokens = 0)
    {
        // Step 1: Strict raw JSON check (reject code fences or surrounding prose and coerce to Other)
        if (string.IsNullOrWhiteSpace(rawModelOutput))
        {
            return CoerceToOther(promptTokens, completionTokens, totalTokens);
        }

        var trimmed = rawModelOutput.Trim();
        if (trimmed.Contains("```", StringComparison.Ordinal) ||
            !trimmed.StartsWith('{') ||
            !trimmed.EndsWith('}'))
        {
            return CoerceToOther(promptTokens, completionTokens, totalTokens);
        }

        // Step 2: Parse JSON object and verify required schema fields (category, confidence, summary)
        JsonElement root;
        try
        {
            using var doc = JsonDocument.Parse(trimmed);
            root = doc.RootElement.Clone();
        }
        catch (JsonException)
        {
            return CoerceToOther(promptTokens, completionTokens, totalTokens);
        }

        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("category", out var categoryElement) ||
            !root.TryGetProperty("confidence", out var confidenceElement) ||
            !root.TryGetProperty("summary", out var summaryElement) ||
            categoryElement.ValueKind != JsonValueKind.String ||
            confidenceElement.ValueKind != JsonValueKind.Number ||
            summaryElement.ValueKind != JsonValueKind.String)
        {
            return CoerceToOther(promptTokens, completionTokens, totalTokens);
        }

        var summary = summaryElement.GetString()?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(summary))
        {
            return CoerceToOther(promptTokens, completionTokens, totalTokens);
        }

        if (summary.Length > 200)
        {
            summary = summary[..200];
        }

        // Step 3: Enforce allowed category allow-list (invented categories coerce to Other)
        var rawCategory = categoryElement.GetString()?.Trim() ?? string.Empty;
        if (!Enum.TryParse<ComplaintCategory>(rawCategory, ignoreCase: false, out var category) ||
            !Enum.IsDefined(category))
        {
            return CoerceToOther(promptTokens, completionTokens, totalTokens);
        }

        // Step 4: Enforce finite confidence within [0.0, 1.0] (out-of-range values coerce to Other)
        if (!confidenceElement.TryGetDouble(out var confidence) ||
            double.IsNaN(confidence) ||
            double.IsInfinity(confidence) ||
            confidence < 0.0 ||
            confidence > 1.0)
        {
            return CoerceToOther(promptTokens, completionTokens, totalTokens);
        }

        return Result<Classification>.Success(
            new Classification(
                Category: category,
                Confidence: confidence,
                Summary: summary,
                PromptTokens: promptTokens,
                CompletionTokens: completionTokens,
                TotalTokens: totalTokens,
                WasCoerced: false));
    }

    private static Result<Classification> CoerceToOther(
        int promptTokens,
        int completionTokens,
        int totalTokens) =>
        Result<Classification>.Success(
            new Classification(
                Category: ComplaintCategory.Other,
                Confidence: 0.0,
                Summary: CoercedSummary,
                PromptTokens: promptTokens,
                CompletionTokens: completionTokens,
                TotalTokens: totalTokens,
                WasCoerced: true));
}
