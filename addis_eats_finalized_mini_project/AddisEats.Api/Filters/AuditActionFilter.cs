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
        _logger.LogInformation(
            "Executing action {ActionName} with {ArgumentCount} bound arguments (CorrelationId: {CorrelationId})",
            actionName,
            context.ActionArguments.Count,
            context.HttpContext.TraceIdentifier);

        await next();
    }
}