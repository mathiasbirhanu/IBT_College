using System.Diagnostics;
using Microsoft.AspNetCore.Routing;

namespace AddisEats.Api.Middleware;

public sealed class RequestTimingMiddleware
{
    public const string RouteTemplateItemKey = "AddisEats.RouteTemplate";
    private const long WarningThresholdMs = 1000;

    private readonly RequestDelegate _next;
    private readonly ILogger<RequestTimingMiddleware> _logger;

    public RequestTimingMiddleware(RequestDelegate next, ILogger<RequestTimingMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var stopwatch = Stopwatch.StartNew();
        var routeTemplate = (context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText
            ?? "unmatched";
        context.Items[RouteTemplateItemKey] = routeTemplate;

        try
        {
            await _next(context);
        }
        catch (Exception exception)
        {
            if (!context.Response.HasStarted)
            {
                context.Response.StatusCode = exception is BadHttpRequestException
                    {
                        StatusCode: StatusCodes.Status413PayloadTooLarge
                    }
                    ? StatusCodes.Status413PayloadTooLarge
                    : StatusCodes.Status500InternalServerError;
            }

            throw;
        }
        finally
        {
            stopwatch.Stop();
            var elapsedMs = stopwatch.ElapsedMilliseconds;
            var statusCode = context.Response.StatusCode;

            if (elapsedMs > WarningThresholdMs)
            {
                _logger.LogWarning(
                    "HTTP {Method} {RouteTemplate} completed with {StatusCode} in {ElapsedMs}ms (CorrelationId: {CorrelationId})",
                    context.Request.Method,
                    routeTemplate,
                    statusCode,
                    elapsedMs,
                    context.TraceIdentifier);
            }
            else
            {
                _logger.LogInformation(
                    "HTTP {Method} {RouteTemplate} completed with {StatusCode} in {ElapsedMs}ms (CorrelationId: {CorrelationId})",
                    context.Request.Method,
                    routeTemplate,
                    statusCode,
                    elapsedMs,
                    context.TraceIdentifier);
            }
        }
    }
}