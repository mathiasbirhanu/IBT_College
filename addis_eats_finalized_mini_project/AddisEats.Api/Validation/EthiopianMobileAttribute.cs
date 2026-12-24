using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;

namespace AddisEats.Api.Validation;

/// <summary>
/// Validates Ethiopian mobile numbers in local (09…/07…) or international
/// (+2519…/+2517…) format. Spaces and hyphens are ignored while validating.
/// Empty values pass so a separate <see cref="RequiredAttribute"/> reports the
/// missing field.
/// </summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Parameter)]
public sealed class EthiopianMobileAttribute : ValidationAttribute
{
    private static readonly Regex EthiopianMobilePattern =
        new(@"\A(?:\+251|0)[79]\d{8}\z", RegexOptions.CultureInvariant | RegexOptions.Compiled);

    public EthiopianMobileAttribute()
    {
        ErrorMessage = "Provide a valid Ethiopian mobile number, for example 0911234567 or +251911234567.";
    }

    public override bool IsValid(object? value)
    {
        if (value is null)
        {
            return true;
        }

        if (value is not string text)
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(text))
        {
            return true;
        }

        var normalized = text.Trim()
            .Replace(" ", string.Empty, StringComparison.Ordinal)
            .Replace("-", string.Empty, StringComparison.Ordinal);
        return EthiopianMobilePattern.IsMatch(normalized);
    }
}
