namespace AddisEats.Api.Models;

/// <summary>
/// The single envelope used by every collection endpoint. All collection
/// responses expose the same shape: <c>items</c>, <c>page</c>, <c>limit</c>,
/// <c>total</c>, and <c>totalPages</c>.
/// </summary>
public sealed record CollectionResponse<T>
{
    /// <summary>The items on the current page.</summary>
    public required IReadOnlyList<T> Items { get; init; }

    /// <summary>One-based page number of this response.</summary>
    public required int Page { get; init; }

    /// <summary>Maximum number of items allowed on a page.</summary>
    public required int Limit { get; init; }

    /// <summary>Total number of items matching the filter before paging.</summary>
    public required int Total { get; init; }

    /// <summary>Number of pages at the current limit.</summary>
    public required int TotalPages { get; init; }
}
