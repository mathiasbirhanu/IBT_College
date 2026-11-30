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
            var routeTemplate = context.Items.TryGetValue(
                RequestTimingMiddleware.RouteTemplateItemKey,
                out var routeValue) && routeValue is string knownRoute
                ? knownRoute
                : "unmatched";
            _logger.LogError(
                "Unhandled {ExceptionType} while processing {Method} {RouteTemplate} (CorrelationId: {CorrelationId})",
                exception.GetType().Name,
                context.Request.Method,
                routeTemplate,
                context.TraceIdentifier);

            if (context.Response.HasStarted)
            {
                throw;
            }

            var problem = new ProblemDetails
            {
                Status = StatusCodes.Status500InternalServerError,
                Title = "An unexpected error occurred.",
                Instance = context.Request.Path
            };
            problem.Extensions["traceId"] = context.TraceIdentifier;

            context.Response.Clear();
            context.Response.StatusCode = StatusCodes.Status500InternalServerError;
            context.Response.ContentType = "application/problem+json";
            await context.Response.WriteAsJsonAsync(problem);
        }
    }
}
