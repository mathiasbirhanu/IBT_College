using Microsoft.Extensions.Options;

namespace AddisEats.Api.Services.FileStorage;

public sealed class LocalFileStorage : IFileStorage
{
    private static readonly HashSet<string> AllowedFolders =
        new(StringComparer.Ordinal)
        {
            "menu-items",
            "courier-confirmations"
        };

    private static readonly IReadOnlyDictionary<string, string> ContentTypes =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [".jpg"] = "image/jpeg",
            [".jpeg"] = "image/jpeg",
            [".png"] = "image/png",
            [".webp"] = "image/webp"
        };

    private readonly string _rootPath;

    public LocalFileStorage(
        IOptions<FileStorageOptions> options,
        IWebHostEnvironment environment)
    {
        if (string.IsNullOrWhiteSpace(options.Value.RootPath))
        {
            throw new InvalidOperationException("FileStorage:RootPath is not configured.");
        }

        _rootPath = Path.GetFullPath(options.Value.RootPath);
        var repositoryRoot = FindRepositoryRoot(environment.ContentRootPath);
        if (IsWithinDirectory(_rootPath, environment.ContentRootPath) ||
            (!string.IsNullOrWhiteSpace(environment.WebRootPath) &&
             IsWithinDirectory(_rootPath, environment.WebRootPath)) ||
            (repositoryRoot is not null && IsWithinDirectory(_rootPath, repositoryRoot)))
        {
            throw new InvalidOperationException(
                "FileStorage:RootPath must be outside the application, web, and repository roots.");
        }
    }

    public async Task<StoredFileResult> SaveAsync(
        Stream content,
        string originalFileName,
        string contentType,
        string subfolder,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (!content.CanRead || !content.CanSeek)
        {
            throw new ArgumentException("Upload streams must be readable and seekable.", nameof(content));
        }

        var folder = ValidateFolder(subfolder);
        var displayName = NormalizeDisplayName(originalFileName);
        var extension = Path.GetExtension(displayName).ToLowerInvariant();
        if (!ContentTypes.TryGetValue(extension, out var expectedContentType) ||
            !string.Equals(expectedContentType, contentType, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("The file extension and content type are not supported.");
        }

        var directory = Path.Combine(_rootPath, folder);
        Directory.CreateDirectory(directory);

        var storedFileName = $"{Guid.NewGuid():N}{extension}";
        var fullPath = GetSafePath(folder, storedFileName);
        content.Position = 0;
        var created = false;
        long sizeBytes;
        try
        {
            await using var destination = new FileStream(
                fullPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                bufferSize: 81920,
                useAsync: true);
            created = true;
            await content.CopyToAsync(destination, cancellationToken);
            sizeBytes = destination.Length;
        }
        catch
        {
            if (created && File.Exists(fullPath))
            {
                File.Delete(fullPath);
            }

            throw;
        }

        return new StoredFileResult(
            storedFileName,
            Path.Combine(folder, storedFileName).Replace('\\', '/'),
            displayName,
            expectedContentType,
            sizeBytes);
    }

    public Task<(Stream Content, string ContentType)?> OpenReadAsync(
        string subfolder,
        string storedFileName,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var folder = ValidateFolder(subfolder);
        var fullPath = GetSafePath(folder, storedFileName);
        if (!File.Exists(fullPath))
        {
            return Task.FromResult<(Stream, string)?>(null);
        }

        var contentType = ContentTypes[Path.GetExtension(storedFileName)];
        Stream content = new FileStream(
            fullPath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 81920,
            useAsync: true);
        return Task.FromResult<(Stream, string)?>((content, contentType));
    }

    public Task DeleteAsync(
        string subfolder,
        string storedFileName,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var fullPath = GetSafePath(ValidateFolder(subfolder), storedFileName);
        if (File.Exists(fullPath))
        {
            File.Delete(fullPath);
        }

        return Task.CompletedTask;
    }

    private string GetSafePath(string folder, string storedFileName)
    {
        if (!Guid.TryParseExact(Path.GetFileNameWithoutExtension(storedFileName), "N", out _) ||
            Path.GetFileName(storedFileName) != storedFileName ||
            !ContentTypes.ContainsKey(Path.GetExtension(storedFileName)))
        {
            throw new ArgumentException("Invalid stored file name.", nameof(storedFileName));
        }

        var path = Path.GetFullPath(Path.Combine(_rootPath, folder, storedFileName));
        var relativePath = Path.GetRelativePath(_rootPath, path);
        if (relativePath.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) ||
            relativePath == ".." ||
            Path.IsPathRooted(relativePath))
        {
            throw new UnauthorizedAccessException("Resolved file path escapes storage root.");
        }

        return path;
    }

    private static string ValidateFolder(string folder)
    {
        if (!AllowedFolders.Contains(folder))
        {
            throw new ArgumentException("Invalid storage subfolder.", nameof(folder));
        }

        return folder;
    }

    private static string NormalizeDisplayName(string originalFileName)
    {
        var name = Path.GetFileName(
            originalFileName.Replace('\\', Path.DirectorySeparatorChar)
                .Replace('/', Path.DirectorySeparatorChar));
        var safeName = new string(name.Where(character => !char.IsControl(character)).Take(255).ToArray());
        if (string.IsNullOrWhiteSpace(safeName))
        {
            throw new ArgumentException("A display file name is required.", nameof(originalFileName));
        }

        return safeName;
    }

    private static bool IsWithinDirectory(string path, string directory)
    {
        var fullDirectory = Path.GetFullPath(directory);
        var relativePath = Path.GetRelativePath(fullDirectory, path);
        return relativePath == "." ||
               (!Path.IsPathRooted(relativePath) &&
                relativePath != ".." &&
                !relativePath.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal));
    }

    private static string? FindRepositoryRoot(string directory)
    {
        DirectoryInfo? current = new(Path.GetFullPath(directory));
        while (current is not null)
        {
            if (Directory.Exists(Path.Combine(current.FullName, ".git")) ||
                File.Exists(Path.Combine(current.FullName, ".git")))
            {
                return current.FullName;
            }

            current = current.Parent;
        }

        return null;
    }
}
