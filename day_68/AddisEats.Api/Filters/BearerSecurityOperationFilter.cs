using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace AddisEats.Api.Filters;

public sealed class BearerSecurityOperationFilter : IOperationFilter
{
    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        var method = context.MethodInfo;
        var controller = method.DeclaringType;
        var allowsAnonymous =
            method.GetCustomAttribute<AllowAnonymousAttribute>(inherit: true) is not null ||
            controller?.GetCustomAttribute<AllowAnonymousAttribute>(inherit: true) is not null;
        if (allowsAnonymous)
        {
            return;
        }

        var requiresAuthorization =
            method.GetCustomAttribute<AuthorizeAttribute>(inherit: true) is not null ||
            controller?.GetCustomAttribute<AuthorizeAttribute>(inherit: true) is not null;
        if (!requiresAuthorization)
        {
            return;
        }

        operation.Security ??= [];
        operation.Security.Add(new OpenApiSecurityRequirement
        {
            [new OpenApiSecuritySchemeReference("Bearer", context.Document)] = []
        });
    }
}
