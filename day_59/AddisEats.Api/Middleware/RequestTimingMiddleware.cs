using System.Diagnostics;

namespace AddisEats.Api.Middleware;

public sealed class RequestTimingMiddleware
{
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

        try
        {
            await _next(context);
        }
        catch
        {
            if (!context.Response.HasStarted)
            {
                context.Response.StatusCode = StatusCodes.Status500InternalServerError;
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
                    "HTTP {Method} {Path} completed with {StatusCode} in {ElapsedMs}ms (CorrelationId: {CorrelationId})",
                    context.Request.Method,
                    context.Request.Path,
                    statusCode,
                    elapsedMs,
                    context.TraceIdentifier);
            }
            else
            {
                _logger.LogInformation(
                    "HTTP {Method} {Path} completed with {StatusCode} in {ElapsedMs}ms (CorrelationId: {CorrelationId})",
                    context.Request.Method,
                    context.Request.Path,
                    statusCode,
                    elapsedMs,
                    context.TraceIdentifier);
            }
        }
    }
}