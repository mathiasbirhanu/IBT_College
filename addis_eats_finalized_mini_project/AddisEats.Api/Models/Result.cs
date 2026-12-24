namespace AddisEats.Api.Models;

/// <summary>
/// Outcome of a service operation. Failures carry a code from
/// <see cref="ApiErrorCatalog"/> and, for field-level failures, the field
/// messages that should be returned together in the validation problem.
/// Business rules return a failed result; they never throw.
/// </summary>
public readonly record struct Result<T>(
    bool IsSuccess,
    T? Value,
    string? ErrorCode,
    IReadOnlyDictionary<string, string[]>? FieldErrors)
{
    public bool IsFailure => !IsSuccess;

    public string? ErrorMessage =>
        ErrorCode is null ? null : ApiErrorCatalog.TryGet(ErrorCode)?.Message ?? ErrorCode;

    public static Result<T> Success(T value) =>
        new(true, value, null, null);

    public static Result<T> Failure(
        string errorCode,
        IReadOnlyDictionary<string, string[]>? fieldErrors = null) =>
        new(false, default, errorCode, fieldErrors);

    public static Result<T> Failure(string errorCode, string field, string message) =>
        new(
            false,
            default,
            errorCode,
            new Dictionary<string, string[]>(StringComparer.Ordinal)
            {
                [field] = [message]
            });
}
