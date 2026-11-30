using Microsoft.AspNetCore.Mvc;

namespace AddisEats.Api.Middleware;

public sealed class ApiKeyMiddleware
{
    public const string HeaderName = "X-Api-Key";
    private readonly RequestDelegate _next;
    private readonly IConfiguration _configuration;

    public ApiKeyMiddleware(RequestDelegate next, IConfiguration configuration)
    {
        _next = next;
        _configuration = configuration;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var expectedApiKey = _configuration["AdminApiKey"];
        if (string.IsNullOrWhiteSpace(expectedApiKey))
        {
            throw new InvalidOperationException("The AdminApiKey configuration value is required for the admin endpoint.");
        }

        if (!context.Request.Headers.TryGetValue(HeaderName, out var providedKey) ||
            string.IsNullOrWhiteSpace(providedKey) ||
            !string.Equals(providedKey.ToString(), expectedApiKey, StringComparison.Ordinal))
        {
            var problem = new ProblemDetails
            {
                Status = StatusCodes.Status401Unauthorized,
                Title = "UNAUTHORIZED",
                Detail = "Missing or invalid X-Api-Key header.",
                Instance = context.Request.Path
            };

            problem.Extensions["code"] = "UNAUTHORIZED";
            problem.Extensions["traceId"] = context.TraceIdentifier;

            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            context.Response.ContentType = "application/problem+json";
            await context.Response.WriteAsJsonAsync(problem);
            return;
        }

        await _next(context);
    }
}