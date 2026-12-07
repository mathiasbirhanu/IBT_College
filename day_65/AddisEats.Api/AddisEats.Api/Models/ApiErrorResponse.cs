namespace AddisEats.Api.Models;

public sealed record ApiErrorResponse(string Code, string Message, string TraceId);
