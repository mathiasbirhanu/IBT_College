using AddisEats.Api.Models;

namespace AddisEats.Api.Services.FileStorage;

public static class FileUploadPolicy
{
    public const long MaxFileBytes = 5 * 1024 * 1024;
    public const long MaxRequestBytes = 6 * 1024 * 1024;
}

public sealed record ValidatedUpload(
    string OriginalFileName,
    string ContentType);

public static class FileUploadValidator
{
    private static readonly IReadOnlyDictionary<string, string> ExtensionContentTypes =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [".jpg"] = "image/jpeg",
            [".jpeg"] = "image/jpeg",
            [".png"] = "image/png",
            [".webp"] = "image/webp"
        };

    public static async Task<Result<ValidatedUpload>> ValidateAsync(
        IFormFile? file,
        CancellationToken cancellationToken)
    {
        if (file is null || file.Length <= 0 || file.Length > FileUploadPolicy.MaxFileBytes)
        {
            return Result<ValidatedUpload>.Failure(ApiErrorCatalog.FileSizeInvalid);
        }

        var originalFileName = NormalizeDisplayName(file.FileName);
        var extension = Path.GetExtension(originalFileName).ToLowerInvariant();
        if (!ExtensionContentTypes.TryGetValue(extension, out var expectedContentType))
        {
            return Result<ValidatedUpload>.Failure(ApiErrorCatalog.FileExtensionNotAllowed);
        }

        if (!string.Equals(file.ContentType, expectedContentType, StringComparison.OrdinalIgnoreCase))
        {
            return Result<ValidatedUpload>.Failure(ApiErrorCatalog.FileContentTypeNotAllowed);
        }

        await using var content = file.OpenReadStream();
        if (!content.CanSeek)
        {
            return Result<ValidatedUpload>.Failure(ApiErrorCatalog.FileSignatureMismatch);
        }

        var header = new byte[12];
        var bytesRead = 0;
        while (bytesRead < header.Length)
        {
            var read = await content.ReadAsync(header.AsMemory(bytesRead), cancellationToken);
            if (read == 0)
            {
                break;
            }

            bytesRead += read;
        }

        content.Position = 0;

        if (!HasValidSignature(header, bytesRead, extension))
        {
            return Result<ValidatedUpload>.Failure(ApiErrorCatalog.FileSignatureMismatch);
        }

        return Result<ValidatedUpload>.Success(
            new ValidatedUpload(originalFileName, expectedContentType));
    }

    private static bool HasValidSignature(byte[] header, int bytesRead, string extension) =>
        extension switch
        {
            ".jpg" or ".jpeg" =>
                bytesRead >= 3 &&
                header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF,
            ".png" =>
                bytesRead >= 8 &&
                header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E && header[3] == 0x47 &&
                header[4] == 0x0D && header[5] == 0x0A && header[6] == 0x1A && header[7] == 0x0A,
            ".webp" =>
                bytesRead >= 12 &&
                header[0] == 0x52 && header[1] == 0x49 && header[2] == 0x46 && header[3] == 0x46 &&
                header[8] == 0x57 && header[9] == 0x45 && header[10] == 0x42 && header[11] == 0x50,
            _ => false
        };

    private static string NormalizeDisplayName(string originalFileName)
    {
        var name = Path.GetFileName(
            originalFileName.Replace('\\', Path.DirectorySeparatorChar)
                .Replace('/', Path.DirectorySeparatorChar));
        return new string(name.Where(character => !char.IsControl(character)).Take(255).ToArray());
    }
}
