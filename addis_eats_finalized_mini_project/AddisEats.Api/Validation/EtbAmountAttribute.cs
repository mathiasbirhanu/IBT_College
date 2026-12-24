using System.Globalization;

namespace AddisEats.Api.Validation;

/// <summary>
/// Validates an Ethiopian birr (ETB) amount: positive, within a sane catalog
/// bound, and expressed with at most two decimal places (santim). This is a
/// unit/listing amount, never a client-supplied order total.
/// </summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Parameter)]
public sealed class EtbAmountAttribute : System.ComponentModel.DataAnnotations.ValidationAttribute
{
    public const decimal DefaultMinimum = 1m;
    public const decimal DefaultMaximum = 100000m;

    public EtbAmountAttribute()
    {
        ErrorMessage = "Amount must be a positive ETB value with at most two decimal places.";
    }

    public decimal Minimum { get; set; } = DefaultMinimum;

    public decimal Maximum { get; set; } = DefaultMaximum;

    public override bool IsValid(object? value)
    {
        if (value is null)
        {
            return true;
        }

        decimal amount;
        try
        {
            amount = Convert.ToDecimal(value, CultureInfo.InvariantCulture);
        }
        catch (Exception exception) when (exception is FormatException or InvalidCastException or OverflowException)
        {
            return false;
        }

        if (amount < Minimum || amount > Maximum)
        {
            return false;
        }

        // Reject fractional santim such as 12.345 while allowing 12.34 and 12.340.
        return decimal.Round(amount, 2, MidpointRounding.AwayFromZero) == amount;
    }
}
