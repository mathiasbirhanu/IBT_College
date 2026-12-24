using System.Text.Json;
using AddisEats.Api.Models;
using Microsoft.AspNetCore.Mvc;

namespace AddisEats.Api.Middleware;

/// <summary>
/// Outermost middleware: catches every unhandled exception, logs the trace id
/// and error class, and returns the single ProblemDetails error shape with a
/// catalogue code. No exception message or stack trace ever reaches a client.
/// Input the caller got wrong is mapped to 4xx codes; everything else is 500.
/// </summary>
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
            if (exception is OperationCanceledException && context.RequestAborted.IsCancellationRequested)
            {
                _logger.LogInformation(
                    "Client aborted the request for {Method} {RouteTemplate} (TraceId: {TraceId})",
                    context.Request.Method,
                    GetRouteTemplate(context),
                    context.TraceIdentifier);
                return;
            }

            var code = ClassifyException(exception);
            var statusCode = ApiErrorCatalog.Get(code).StatusCode;
            var traceId = context.TraceIdentifier;
            var routeTemplate = GetRouteTemplate(context);

            if (statusCode >= StatusCodes.Status500InternalServerError)
            {
                _logger.LogError(
                    "Unhandled {ExceptionType} produced {StatusCode} for {Method} {RouteTemplate} (TraceId: {TraceId})",
                    exception.GetType().Name,
                    statusCode,
                    context.Request.Method,
                    routeTemplate,
                    traceId);
            }
            else
            {
                _logger.LogWarning(
                    "Rejected {ExceptionType} with {StatusCode} for {Method} {RouteTemplate} (TraceId: {TraceId})",
                    exception.GetType().Name,
                    statusCode,
                    context.Request.Method,
                    routeTemplate,
                    traceId);
            }

            if (context.Response.HasStarted)
            {
                throw;
            }

            context.Response.Clear();
            await ApiProblems.WriteAsync(context, code, cancellationToken: context.RequestAborted);
        }
    }

    private static string ClassifyException(Exception exception) => exception switch
    {
        BadHttpRequestException { StatusCode: StatusCodes.Status413PayloadTooLarge } =>
            ApiErrorCatalog.PayloadTooLarge,
        BadHttpRequestException { StatusCode: StatusCodes.Status415UnsupportedMediaType } =>
            ApiErrorCatalog.UnsupportedMediaType,
        BadHttpRequestException => ApiErrorCatalog.ValidationFailed,
        JsonException => ApiErrorCatalog.ValidationFailed,
        InvalidDataException => ApiErrorCatalog.ValidationFailed,
        _ => ApiErrorCatalog.InternalError
    };

    private static string GetRouteTemplate(HttpContext context) =>
        context.Items.TryGetValue(RequestTimingMiddleware.RouteTemplateItemKey, out var routeValue) &&
        routeValue is string knownRoute
            ? knownRoute
            : "unmatched";
}
