using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;

namespace AddisEats.Api.Models;

/// <summary>
/// Query parameters for listing restaurants. Optional filters are nullable so
/// an absent value is distinguishable from a supplied one; paging values have
/// defaults on the class.
/// </summary>
public sealed class RestaurantQuery
{
    /// <summary>Optional single area filter, matched case-insensitively.</summary>
    /// <example>Bole</example>
    [FromQuery(Name = "area")]
    public string? Area { get; set; }

    /// <summary>
    /// Optional multi-value area filter. Supply repeated query keys
    /// (<c>?areas=Bole&amp;areas=Piassa</c>) or comma-separated values.
    /// </summary>
    /// <example>Bole</example>
    [FromQuery(Name = "areas")]
    public string[]? Areas { get; set; }

    /// <summary>Optional maximum delivery fee in ETB; restaurants with a fee up to this value match.</summary>
    /// <example>60</example>
    [FromQuery(Name = "maxFeeEtb")]
    [Range(0, 1000000, ErrorMessage = "MaxFeeEtb must be between 0 and 1,000,000.")]
    public decimal? MaxFeeEtb { get; set; }

    /// <summary>One-based page number; defaults to 1.</summary>
    /// <example>1</example>
    [FromQuery(Name = "page")]
    [DefaultValue(1)]
    [Range(1, int.MaxValue, ErrorMessage = "Page must be at least 1.")]
    public int? Page { get; set; } = 1;

    /// <summary>Page size; defaults to 20 and is capped at 50.</summary>
    /// <example>20</example>
    [FromQuery(Name = "limit")]
    [DefaultValue(20)]
    [Range(1, 50, ErrorMessage = "Limit must be between 1 and 50.")]
    public int? Limit { get; set; } = 20;
}
