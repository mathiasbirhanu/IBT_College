namespace AddisEats.Api.Models;

/// <summary>Reports that an authenticated request reached the admin status route.</summary>
/// <param name="Status">Fixed status text, for example Authenticated admin route.</param>
/// <param name="TraceId">Request trace identifier used for diagnostics.</param>
public sealed record AdminStatusResponse(string Status, string TraceId);
