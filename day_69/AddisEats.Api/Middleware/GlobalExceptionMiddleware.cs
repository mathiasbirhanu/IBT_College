using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace AddisEats.Api.Middleware;

public sealed class GlobalExceptionMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<GlobalExceptionMiddleware> _logger;

    public GlobalExceptionMiddleware(
        RequestDelegate next,
        ILogger<GlobalExceptionMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (Exception exception)
        {
            var statusCode = exception is BadHttpRequestException
                {
                    StatusCode: StatusCodes.Status413PayloadTooLarge
                }
                ? StatusCodes.Status413PayloadTooLarge
                : StatusCodes.Status500InternalServerError;
            var routeTemplate = context.Items.TryGetValue(
                RequestTimingMiddleware.RouteTemplateItemKey,
                out var routeValue) && routeValue is string knownRoute
                ? knownRoute
                : "unmatched";
            _logger.LogError(
                "Request failed with {StatusCode} while processing {Method} {RouteTemplate} (CorrelationId: {CorrelationId})",
                statusCode,
                context.Request.Method,
                routeTemplate,
                context.TraceIdentifier);

            if (context.Response.HasStarted)
            {
                throw;
            }

            var problem = new ProblemDetails
            {
                Status = statusCode,
                Title = statusCode == StatusCodes.Status413PayloadTooLarge
                    ? "Request body too large."
                    : "An unexpected error occurred.",
                Detail = statusCode == StatusCodes.Status413PayloadTooLarge
                    ? "The request body exceeds the allowed size."
                    : null,
                Instance = context.Request.Path
            };
            problem.Extensions["traceId"] = context.TraceIdentifier;
            context.Response.Clear();
            context.Response.StatusCode = statusCode;
            context.Response.ContentType = "application/problem+json";
            await context.Response.WriteAsJsonAsync(
                problem,
                options: null,
                contentType: "application/problem+json");
        }
    }
}
