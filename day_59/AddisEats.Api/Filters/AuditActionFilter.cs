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
        var serializableArguments = context.ActionArguments
            .Where(argument => argument.Value is not CancellationToken)
            .ToDictionary(argument => argument.Key, argument => argument.Value);
        var serializedArgs = JsonSerializer.Serialize(serializableArguments);

        _logger.LogInformation(
            "Audit action {ActionName} arguments {BoundArguments} (CorrelationId: {CorrelationId})",
            actionName,
            serializedArgs,
            context.HttpContext.TraceIdentifier);

        await next();
    }
}