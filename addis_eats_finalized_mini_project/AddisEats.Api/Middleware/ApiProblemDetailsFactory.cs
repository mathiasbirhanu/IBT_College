using AddisEats.Api.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace AddisEats.Api.Middleware;

/// <summary>
/// Ensures framework-generated client errors (for example 415 Unsupported
/// Media Type from [Consumes]) use the same ProblemDetails + code + traceId +
/// errors shape as every controller and middleware error response.
/// </summary>
public sealed class ApiProblemDetailsFactory : ProblemDetailsFactory
{
    public override ProblemDetails CreateProblemDetails(
        HttpContext httpContext,
        int? statusCode = null,
        string? title = null,
        string? type = null,
        string? detail = null,
        string? instance = null)
    {
        var status = statusCode ?? StatusCodes.Status500InternalServerError;
        return ApiProblems.Create(httpContext, CodeForStatus(status));
    }

    public override ValidationProblemDetails CreateValidationProblemDetails(
        HttpContext httpContext,
        ModelStateDictionary modelStateDictionary,
        int? statusCode = null,
        string? title = null,
        string? type = null,
        string? detail = null,
        string? instance = null)
    {
        var definition = ApiErrorCatalog.Get(ApiErrorCatalog.ValidationFailed);
        var problem = new ValidationProblemDetails
        {
            Type = $"https://addiseats.example/problems/{ApiErrorCatalog.ValidationFailed.ToLowerInvariant()}",
            Title = definition.Title,
            Status = statusCode ?? definition.StatusCode,
            Detail = definition.Message,
            Instance = httpContext.Request.Path
        };
        foreach (var (field, messages) in ApiProblems.FromModelState(modelStateDictionary))
        {
            problem.Errors[field] = messages;
        }

        problem.Extensions["code"] = ApiErrorCatalog.ValidationFailed;
        problem.Extensions["traceId"] = httpContext.TraceIdentifier;
        return problem;
    }

    private static string CodeForStatus(int statusCode) => statusCode switch
    {
        StatusCodes.Status400BadRequest => ApiErrorCatalog.ValidationFailed,
        StatusCodes.Status401Unauthorized => ApiErrorCatalog.Unauthorized,
        StatusCodes.Status403Forbidden => ApiErrorCatalog.Forbidden,
        StatusCodes.Status404NotFound => ApiErrorCatalog.RouteNotFound,
        StatusCodes.Status405MethodNotAllowed => ApiErrorCatalog.MethodNotAllowed,
        StatusCodes.Status413PayloadTooLarge => ApiErrorCatalog.PayloadTooLarge,
        StatusCodes.Status415UnsupportedMediaType => ApiErrorCatalog.UnsupportedMediaType,
        StatusCodes.Status429TooManyRequests => ApiErrorCatalog.RateLimited,
        _ => ApiErrorCatalog.InternalError
    };
}
