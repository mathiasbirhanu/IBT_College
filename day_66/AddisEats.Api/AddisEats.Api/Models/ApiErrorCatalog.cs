namespace AddisEats.Api.Models;

public static class ApiErrorCatalog
{
    public const string FileSizeInvalid = "FILE_SIZE_INVALID";
    public const string FileExtensionNotAllowed = "FILE_EXTENSION_NOT_ALLOWED";
    public const string FileContentTypeNotAllowed = "FILE_CONTENT_TYPE_NOT_ALLOWED";
    public const string FileSignatureMismatch = "FILE_SIGNATURE_MISMATCH";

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
        _ => throw new ArgumentOutOfRangeException(nameof(code), "Unknown API error code.")
    };
}
