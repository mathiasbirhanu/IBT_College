using AddisEats.Api.Services.MenuItemServices;
using AddisEats.Api.Services.OrderServices;
using Microsoft.Extensions.Options;

namespace AddisEats.Api.Services.FileStorage;

/// <summary>Outcome of one orphan sweep over the upload storage root.</summary>
public sealed record OrphanSweepResult(
    int Scanned,
    int Deleted,
    int Kept,
    int Errors);

/// <summary>
/// Deletes stored files that are no longer referenced by any menu item photo
/// or order delivery confirmation and that are older than a grace period.
/// Registered scoped: the sweeper resolves one instance per run inside a
/// fresh DI scope, so the scan never shares state with another run.
/// </summary>
public interface IOrphanedFileScanner
{
    /// <summary>Runs one sweep; token checks run between files.</summary>
    OrphanSweepResult Sweep(TimeSpan gracePeriod, CancellationToken cancellationToken);
}

public sealed class OrphanedFileScanner : IOrphanedFileScanner
{
    // Mirrors LocalFileStorage's allowed folders and extensions: the sweep
    // only ever considers files the storage service could have written.
    private static readonly string[] SweptFolders = ["menu-items", "courier-confirmations"];

    private static readonly HashSet<string> AllowedExtensions =
        new(StringComparer.OrdinalIgnoreCase) { ".jpg", ".jpeg", ".png", ".webp" };

    private readonly IMenuItemService _menuItemService;
    private readonly IOrderService _orderService;
    private readonly string _rootPath;
    private readonly ILogger<OrphanedFileScanner> _logger;

    public OrphanedFileScanner(
        IMenuItemService menuItemService,
        IOrderService orderService,
        IOptions<FileStorageOptions> options,
        IWebHostEnvironment environment,
        ILogger<OrphanedFileScanner> logger)
    {
        _menuItemService = menuItemService;
        _orderService = orderService;
        _logger = logger;
        var rootPath = Path.GetFullPath(options.Value.RootPath);
        RepositoryPathGuard.EnsureOutsideRepositoryRoots(
            rootPath,
            environment.ContentRootPath,
            environment.WebRootPath);
        _rootPath = rootPath;
    }

    public OrphanSweepResult Sweep(TimeSpan gracePeriod, CancellationToken cancellationToken)
    {
        var referenced = new HashSet<string>(StringComparer.Ordinal);
        foreach (var name in _menuItemService.GetReferencedPhotoFileNames())
        {
            referenced.Add(name);
        }

        foreach (var name in _orderService.GetReferencedConfirmationFileNames())
        {
            referenced.Add(name);
        }

        var cutoffUtc = DateTimeOffset.UtcNow.Subtract(gracePeriod);
        var scanned = 0;
        var deleted = 0;
        var kept = 0;
        var errors = 0;

        foreach (var folder in SweptFolders)
        {
            var directory = Path.Combine(_rootPath, folder);
            if (!Directory.Exists(directory))
            {
                continue;
            }

            foreach (var filePath in Directory.EnumerateFiles(directory))
            {
                cancellationToken.ThrowIfCancellationRequested();
                scanned++;
                var fileName = Path.GetFileName(filePath);
                if (!IsSweepCandidate(fileName) || referenced.Contains(fileName))
                {
                    kept++;
                    continue;
                }

                // A file younger than the grace period is never deleted: an
                // upload whose reference write has not landed yet is not an
                // orphan, it is still in flight.
                if (File.GetLastWriteTimeUtc(filePath) > cutoffUtc)
                {
                    kept++;
                    continue;
                }

                try
                {
                    File.Delete(filePath);
                    deleted++;
                    _logger.LogDebug(
                        "Deleted orphaned stored file {Folder}/{StoredFileName}",
                        folder,
                        fileName);
                }
                catch (Exception exception) when (
                    exception is IOException or UnauthorizedAccessException)
                {
                    errors++;
                    _logger.LogWarning(
                        "Could not delete orphaned file {Folder}/{StoredFileName}: {ExceptionType}",
                        folder,
                        fileName,
                        exception.GetType().Name);
                }
            }
        }

        return new OrphanSweepResult(scanned, deleted, kept, errors);
    }

    private static bool IsSweepCandidate(string fileName) =>
        Guid.TryParseExact(Path.GetFileNameWithoutExtension(fileName), "N", out _) &&
        AllowedExtensions.Contains(Path.GetExtension(fileName));
}
