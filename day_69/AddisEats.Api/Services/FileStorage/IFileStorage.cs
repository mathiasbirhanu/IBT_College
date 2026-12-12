namespace AddisEats.Api.Services.FileStorage;

public sealed record StoredFileResult(
    string StoredFileName,
    string RelativePath,
    string OriginalFileName,
    string ContentType,
    long SizeBytes);

public interface IFileStorage
{
    Task<StoredFileResult> SaveAsync(
        Stream content,
        string originalFileName,
        string contentType,
        string subfolder,
        CancellationToken cancellationToken = default);

    Task<(Stream Content, string ContentType)?> OpenReadAsync(
        string subfolder,
        string storedFileName,
        CancellationToken cancellationToken = default);

    Task DeleteAsync(
        string subfolder,
        string storedFileName,
        CancellationToken cancellationToken = default);
}
