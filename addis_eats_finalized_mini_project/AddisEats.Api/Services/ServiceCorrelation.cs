using System.Diagnostics;

namespace AddisEats.Api.Services;

internal static class ServiceCorrelation
{
    public static string GetId(IHttpContextAccessor httpContextAccessor) =>
        httpContextAccessor.HttpContext?.TraceIdentifier
        ?? Activity.Current?.TraceId.ToString()
        ?? "background";
}
