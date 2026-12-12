namespace AddisEats.Api.Models;

public static class ApiErrorCatalog
{
    public const string FileSizeInvalid = "FILE_SIZE_INVALID";
    public const string FileExtensionNotAllowed = "FILE_EXTENSION_NOT_ALLOWED";
    public const string FileContentTypeNotAllowed = "FILE_CONTENT_TYPE_NOT_ALLOWED";
    public const string FileSignatureMismatch = "FILE_SIGNATURE_MISMATCH";

    public const string ComplaintTextInvalid = "COMPLAINT_TEXT_INVALID";
    public const string ComplaintAiDisabled = "COMPLAINT_AI_DISABLED";
    public const string ComplaintAiTimeout = "COMPLAINT_AI_TIMEOUT";
    public const string ComplaintAiProviderError = "COMPLAINT_AI_PROVIDER_ERROR";
    public const string ComplaintAiInvalidResponse = "COMPLAINT_AI_INVALID_RESPONSE";
    public const string ComplaintAiCoercedToOther = "COMPLAINT_AI_COERCED_TO_OTHER";

    public static (int StatusCode, string Message) Get(string code) => code switch
    {
        FileSizeInvalid =>
            (StatusCodes.Status400BadRequest, "The file must be non-empty and no larger than 5 MiB."),
        FileExtensionNotAllowed =>
            (StatusCodes.Status422UnprocessableEntity, "Only JPEG, PNG, and WebP files are allowed."),
        FileContentTypeNotAllowed =>
            (StatusCodes.Status415UnsupportedMediaType, "The declared file content type does not match an allowed image type."),
        FileSignatureMismatch =>
            (StatusCodes.Status422UnprocessableEntity, "The file contents do not match the declared image type."),
        ComplaintTextInvalid =>
            (StatusCodes.Status400BadRequest, "Complaint text is required and must not exceed 2,000 characters."),
        ComplaintAiDisabled =>
            (StatusCodes.Status503ServiceUnavailable, "Automated complaint classification is disabled."),
        ComplaintAiTimeout =>
            (StatusCodes.Status504GatewayTimeout, "Automated complaint classification timed out."),
        ComplaintAiProviderError =>
            (StatusCodes.Status502BadGateway, "Automated complaint classification provider failed."),
        ComplaintAiInvalidResponse =>
            (StatusCodes.Status502BadGateway, "Automated complaint classification returned an invalid response."),
        ComplaintAiCoercedToOther =>
            (StatusCodes.Status200OK, "Unusable classification output was safely coerced to Other."),
        _ => throw new ArgumentOutOfRangeException(nameof(code), "Unknown API error code.")
    };
}
