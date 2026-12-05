1. CorrelationIdMiddleware
Accept X-Correlation-Id from incoming headers or generate a new GUID, assign context.TraceIdentifier, open an ILogger scope with CorrelationId, and write X-Correlation-Id to the response headers before calling _next(context):

using System.Diagnostics;

namespace AddisEats.Api.Middleware;

public sealed class CorrelationIdMiddleware
{
    public const string HeaderName = "X-Correlation-Id";

    private readonly RequestDelegate _next;
    private readonly ILogger<CorrelationIdMiddleware> _logger;

    public CorrelationIdMiddleware(RequestDelegate next, ILogger<CorrelationIdMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var correlationId = context.Request.Headers.TryGetValue(HeaderName, out var incoming) &&
                            !string.IsNullOrWhiteSpace(incoming)
            ? incoming.ToString().Trim()
            : Guid.NewGuid().ToString("N");

        context.TraceIdentifier = correlationId;
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[HeaderName] = correlationId;
            return Task.CompletedTask;
        });

        using (_logger.BeginScope(new Dictionary<string, object>
        {
            ["CorrelationId"] = correlationId
        }))
        {
            await _next(context);
        }
    }
}

2. RequestTimingMiddleware
Measure elapsed milliseconds using Stopwatch, and log Information for requests at or under 1000ms and Warning above 1000ms:
using System.Diagnostics;

namespace AddisEats.Api.Middleware;

public sealed class RequestTimingMiddleware
{
    private const long SlowRequestThresholdMs = 1000;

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
        finally
        {
            stopwatch.Stop();
            var elapsedMs = stopwatch.ElapsedMilliseconds;
            var statusCode = context.Response.StatusCode;

            if (elapsedMs > SlowRequestThresholdMs)
            {
                _logger.LogWarning(
                    "Slow request {Method} {Path} responded {StatusCode} in {ElapsedMs}ms (CorrelationId: {CorrelationId})",
                    context.Request.Method,
                    context.Request.Path,
                    statusCode,
                    elapsedMs,
                    context.TraceIdentifier);
            }
            else
            {
                _logger.LogInformation(
                    "Request {Method} {Path} responded {StatusCode} in {ElapsedMs}ms (CorrelationId: {CorrelationId})",
                    context.Request.Method,
                    context.Request.Path,
                    statusCode,
                    elapsedMs,
                    context.TraceIdentifier);
            }
        }
    }
}
3. Registering Both and Verifying Correlation ID in Timing Logs Place CorrelationIdMiddleware first (right after global exception handling) and RequestTimingMiddleware immediately after it so CorrelationId is already active in context.TraceIdentifier and the ILogger scope when timing completes:

app.UseMiddleware<GlobalExceptionMiddleware>();
app.UseMiddleware<CorrelationIdMiddleware>();
app.UseMiddleware<RequestTimingMiddleware>();

Because CorrelationIdMiddleware runs before RequestTimingMiddleware and opens the ILogger scope around _next(context), {CorrelationId} appears in both the structured scope state and the timing message template.

4. ApiKeyMiddleware on an /admin Branch via Map Check X-Api-Key and short-circuit with 401 Unauthorized (ProblemDetails) when missing or invalid, then branch /admin using app.Map("/admin", ...):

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
        if (string.IsNullOrWhiteSpace(expectedApiKey) ||
            !context.Request.Headers.TryGetValue(HeaderName, out var providedKey) ||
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

Branching in Program.cs:

app.Map("/admin", adminApp =>
{
    adminApp.UseMiddleware<ApiKeyMiddleware>();
    adminApp.Run(async context =>
    {
        await context.Response.WriteAsJsonAsync(new
        {
            status = "Admin branch authorized",
            traceId = context.TraceIdentifier
        });
    });
});
5. Scoped Service: Constructor vs. InvokeAsync
Scoped service in constructor: Convention middleware is instantiated once as a singleton when building the pipeline. Injecting a Scoped service directly into the constructor either throws a captive-dependency/scope resolution error at startup or captures a single scoped instance across unrelated requests instead of one per request.

Two concurrent terminals (constructor injection): Record startup failure or shared-instance behavior when hitting the endpoint simultaneously from two terminals.

Scoped service in InvokeAsync: ASP.NET Core resolves parameters on InvokeAsync per request from the current request IServiceScope, giving each concurrent terminal request its own isolated scoped instance.
public sealed class ScopedProbeMiddleware
{
    private readonly RequestDelegate _next;

    public ScopedProbeMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context, IMenuService menuService)
    {
        // menuService is resolved per request from the active request scope
        await _next(context);
    }
}
6. Scratch Branch Experiment: UseAuthorization Before UseAuthentication
On a scratch branch (git checkout -b experiment/auth-order), swap app.UseAuthorization() ahead of app.UseAuthentication():
app.UseAuthorization();   // Wrong order: runs before authentication populates HttpContext.User
app.UseAuthentication();

Call a protected endpoint with a valid token and record:

Exact HTTP response (often 401 Unauthorized or 403 Forbidden because context.User is still unauthenticated when authorization evaluates [Authorize] policies).

Exact log output showing authorization failing before any authentication handler logs token validation.

Revert the order (UseAuthentication() before UseAuthorization()) once recorded.

7. Audit Action Filter vs. Middleware
Implement IAsyncActionFilter to log the executed action name and its bound ActionArguments:

using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Filters;

namespace AddisEats.Api.Filters;

public sealed class AuditActionFilter : IAsyncActionFilter
{
    private readonly ILogger<AuditActionFilter> _logger;

    public AuditActionFilter(ILogger<AuditActionFilter> logger)
    {
        _logger = logger;
    }

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var actionName = context.ActionDescriptor.DisplayName ?? context.ActionDescriptor.Id;
        var argsJson = JsonSerializer.Serialize(context.ActionArguments);

        _logger.LogInformation(
            "Executing action {ActionName} with bound arguments {BoundArguments} (CorrelationId: {CorrelationId})",
            actionName,
            argsJson,
            context.HttpContext.TraceIdentifier);

        await next();
    }
}

One-line explanation: Middleware runs at the HTTP transport/routing layer before MVC model binding and action selection complete, so it does not have access to MVC's resolved action descriptor or bound ActionArguments dictionary.

8. Documenting Program.cs Pipeline Line by Line in README.mdAdd 
a Middleware Pipeline section in README.md listing each app.Use... / app.Map... call in execution order with a reason for its position:

app.UseMiddleware<GlobalExceptionMiddleware> ()	Wraps the entire pipeline so unhandled errors from any downstream middleware or endpoint return uniform 500 ProblemDetails with a traceId.

app.UseMiddleware<CorrelationIdMiddleware>()	Sets TraceIdentifier, response X-Correlation-Id, and logging scope first so all subsequent logs and timing entries share the ID.

app.UseMiddleware<RequestTimingMiddleware>()	Starts timing before routing/auth/controllers execute and stops in finally to capture total request latency and status code.

app.UseHttpsRedirection()	Redirects plain HTTP requests to HTTPS before authentication or endpoint execution.

app.Map("/admin", ...)	Branches /admin traffic into its dedicated ApiKeyMiddleware sub-pipeline without affecting public routes.

app.UseRouting()	Matches incoming URLs and HTTP methods to endpoints before auth and action execution.

app.UseAuthentication()	Populates HttpContext.User from credentials/tokens before authorization checks run.

app.UseAuthorization()	Evaluates [Authorize] and role policies after authentication and routing have identified the user and target endpoint.

app.MapControllers()	Executes matched controller actions and action filters as the terminal endpoint stage.