using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace AddisEats.Api.Models;

/// <summary>
/// Builds the one error shape used by every rejected request: ProblemDetails
/// plus the catalogue <c>code</c>, the request <c>traceId</c>, and an
/// <c>errors</c> object (empty unless a field-level validation failed). Every
/// response also carries the same type/title/status/detail/instance fields.
/// </summary>
public static class ApiProblems
{
    private static readonly IReadOnlyDictionary<string, string[]> NoFieldErrors =
        new Dictionary<string, string[]>(StringComparer.Ordinal);

    public static ProblemDetails Create(
        HttpContext context,
        string code,
        IReadOnlyDictionary<string, string[]>? errors = null)
    {
        var definition = ApiErrorCatalog.Get(code);
        var problem = new ProblemDetails
        {
            Type = $"https://addiseats.example/problems/{code.ToLowerInvariant()}",
            Title = definition.Title,
            Status = definition.StatusCode,
            Detail = definition.Message,
            Instance = context.Request.Path
        };
        problem.Extensions["code"] = code;
        problem.Extensions["traceId"] = context.TraceIdentifier;
        problem.Extensions["errors"] = errors ?? NoFieldErrors;
        return problem;
    }

    public static ObjectResult ToResult(
        HttpContext context,
        string code,
        IReadOnlyDictionary<string, string[]>? errors = null)
    {
        var problem = Create(context, code, errors);
        return new ObjectResult(problem)
        {
            StatusCode = problem.Status,
            ContentTypes = { "application/problem+json" }
        };
    }

    public static ObjectResult ToResult<T>(HttpContext context, Result<T> result) =>
        result.ErrorCode is null
            ? throw new InvalidOperationException("A successful result has no error response.")
            : ToResult(context, result.ErrorCode, result.FieldErrors);

    public static async Task WriteAsync(
        HttpContext context,
        string code,
        IReadOnlyDictionary<string, string[]>? errors = null,
        CancellationToken cancellationToken = default)
    {
        var problem = Create(context, code, errors);
        context.Response.StatusCode = problem.Status ?? StatusCodes.Status500InternalServerError;
        context.Response.ContentType = "application/problem+json";
        await context.Response.WriteAsJsonAsync(
            problem,
            options: null,
            contentType: "application/problem+json",
            cancellationToken: cancellationToken);
    }

    /// <summary>
    /// Converts every model-state error into the response's fields dictionary
    /// so a caller receives all invalid fields at once. JSON binding errors are
    /// reduced to a safe generic message; exception text never leaves the API.
    /// </summary>
    public static IReadOnlyDictionary<string, string[]> FromModelState(ModelStateDictionary modelState)
    {
        var grouped = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var (rawKey, entry) in modelState)
        {
            if (entry.Errors.Count == 0)
            {
                continue;
            }

            var key = NormalizeKey(rawKey);
            foreach (var modelError in entry.Errors)
            {
                var message = SanitizeMessage(rawKey, modelError.ErrorMessage);
                if (!grouped.TryGetValue(key, out var messages))
                {
                    messages = [];
                    grouped[key] = messages;
                }

                if (!messages.Contains(message, StringComparer.Ordinal))
                {
                    messages.Add(message);
                }
            }
        }

        // When a field is missing, DataAnnotations also reports its length/range
        // rules against the default value. Keep only the required message so
        // the caller gets one clear reason per field.
        foreach (var pair in grouped)
        {
            var requiredMessages = pair.Value
                .Where(message => message.Contains("is required", StringComparison.OrdinalIgnoreCase))
                .ToArray();
            if (requiredMessages.Length > 0)
            {
                pair.Value.Clear();
                pair.Value.AddRange(requiredMessages);
            }
        }

        return grouped.ToDictionary(
            pair => pair.Key,
            pair => pair.Value.ToArray(),
            StringComparer.Ordinal);
    }

    private static string NormalizeKey(string? rawKey)
    {
        var key = rawKey?.Trim() ?? string.Empty;
        if (key.StartsWith("$.", StringComparison.Ordinal))
        {
            key = key[2..];
        }
        else if (key.StartsWith("$[", StringComparison.Ordinal) || key == "$")
        {
            key = string.Empty;
        }

        if (string.IsNullOrEmpty(key) ||
            key.Equals("request", StringComparison.OrdinalIgnoreCase) ||
            key.Equals("model", StringComparison.OrdinalIgnoreCase))
        {
            return "body";
        }

        var segments = key.Split('.', StringSplitOptions.RemoveEmptyEntries);
        for (var index = 0; index < segments.Length; index++)
        {
            var segment = segments[index];
            if (segment.Length > 0)
            {
                segments[index] = char.ToLowerInvariant(segment[0]) + segment[1..];
            }
        }

        return string.Join('.', segments);
    }

    private static string SanitizeMessage(string? rawKey, string? message)
    {
        var key = rawKey ?? string.Empty;
        var text = string.IsNullOrWhiteSpace(message) ? "The value is invalid." : message;

        if (text.Contains("could not be mapped", StringComparison.OrdinalIgnoreCase))
        {
            return "The field is not allowed.";
        }

        var looksLikeBindingException =
            key.StartsWith('$') ||
            text.Contains("JSON", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("LineNumber", StringComparison.Ordinal) ||
            text.Contains("Path:", StringComparison.Ordinal) ||
            text.Contains("System.", StringComparison.Ordinal) ||
            text.Contains("Exception", StringComparison.Ordinal);

        return looksLikeBindingException
            ? "The request body contains malformed or unsupported data."
            : text;
    }
}
