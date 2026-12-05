1. IFileStorage, LocalFileStorage Outside the Project Root, Scoped DI, and .gitignore
Storing uploads outside ContentRootPath (for example, in a sibling AppUploads directory or Path.GetTempPath()-based root) prevents accidental web exposure or bundling into source control.


namespace RestaurantApi.Storage;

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
        string subFolder,
        CancellationToken cancellationToken = default);

    Task<(Stream Stream, string ContentType, string DownloadFileName)?> OpenReadAsync(
        string relativePath,
        CancellationToken cancellationToken = default);

    Task DeleteIfExistsAsync(
        string? relativePath,
        CancellationToken cancellationToken = default);
}

using Microsoft.Extensions.Options;
using RestaurantApi.Storage;

public sealed class FileStorageOptions
{
    public const string SectionName = "FileStorage";

    // Default resolves outside the project folder, e.g. ../RestaurantUploads
    public string RootPath { get; set; } = "../RestaurantUploads";
}

public sealed class LocalFileStorage : IFileStorage
{
    private readonly string _rootFullPath;

    public LocalFileStorage(IHostEnvironment environment, IOptions<FileStorageOptions> options)
    {
        var configured = string.IsNullOrWhiteSpace(options.Value.RootPath)
            ? "../RestaurantUploads"
            : options.Value.RootPath;

        _rootFullPath = Path.GetFullPath(
            Path.IsPathRooted(configured)
                ? configured
                : Path.Combine(environment.ContentRootPath, configured));

        Directory.CreateDirectory(_rootFullPath);
    }

    public async Task<StoredFileResult> SaveAsync(
        Stream content,
        string originalFileName,
        string contentType,
        string subFolder,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);

        // Stream must start at position 0 before reading/copying
        if (content.CanSeek && content.Position != 0)
        {
            content.Position = 0;
        }

        var safeOriginalName = Path.GetFileName(originalFileName);
        var extension = Path.GetExtension(safeOriginalName).ToLowerInvariant();
        var storedFileName = $"{Guid.NewGuid():N}{extension}";

        var targetFolder = GetSafeFolderPath(subFolder);
        Directory.CreateDirectory(targetFolder);

        var fullFilePath = Path.Combine(targetFolder, storedFileName);
        EnsureWithinRoot(fullFilePath);

        await using var fileStream = new FileStream(
            fullFilePath,
            FileMode.CreateNew,
            FileAccess.Write,
            FileShare.None,
            bufferSize: 81920,
            useAsync: true);

        await content.CopyToAsync(fileStream, cancellationToken);
        var length = fileStream.Length;

        var relativePath = Path.GetRelativePath(_rootFullPath, fullFilePath)
            .Replace('\\', '/');

        return new StoredFileResult(
            StoredFileName: storedFileName,
            RelativePath: relativePath,
            OriginalFileName: safeOriginalName,
            ContentType: contentType,
            SizeBytes: length);
    }

    public Task<(Stream Stream, string ContentType, string DownloadFileName)?> OpenReadAsync(
        string relativePath,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(relativePath))
        {
            return Task.FromResult<(Stream, string, string)?>(null);
        }

        var fullPath = Path.GetFullPath(Path.Combine(_rootFullPath, relativePath));
        EnsureWithinRoot(fullPath);

        if (!File.Exists(fullPath))
        {
            return Task.FromResult<(Stream, string, string)?>(null);
        }

        var ext = Path.GetExtension(fullPath).ToLowerInvariant();
        var contentType = ext switch
        {
            ".jpg" or ".jpeg" => "image/jpeg",
            ".png" => "image/png",
            ".webp" => "image/webp",
            _ => "application/octet-stream"
        };

        Stream stream = new FileStream(
            fullPath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 81920,
            useAsync: true);

        return Task.FromResult<(Stream, string, string)?>((stream, contentType, Path.GetFileName(fullPath)));
    }

    public Task DeleteIfExistsAsync(string? relativePath, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(relativePath))
        {
            return Task.CompletedTask;
        }

        var fullPath = Path.GetFullPath(Path.Combine(_rootFullPath, relativePath));
        EnsureWithinRoot(fullPath);

        if (File.Exists(fullPath))
        {
            File.Delete(fullPath);
        }

        return Task.CompletedTask;
    }

    private string GetSafeFolderPath(string subFolder)
    {
        var cleaned = subFolder.Trim('/', '\\');
        var folder = Path.GetFullPath(Path.Combine(_rootFullPath, cleaned));
        EnsureWithinRoot(folder);
        return folder;
    }

    private void EnsureWithinRoot(string candidatePath)
    {
        var rootWithSep = _rootFullPath.EndsWith(Path.DirectorySeparatorChar)
            ? _rootFullPath
            : _rootFullPath + Path.DirectorySeparatorChar;

        if (!candidatePath.StartsWith(rootWithSep, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(candidatePath, _rootFullPath, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Resolved path escapes storage root.");
        }
    }
}
Register in Program.cs as Scoped:

C#
builder.Services.Configure<FileStorageOptions>(
    builder.Configuration.GetSection(FileStorageOptions.SectionName));
builder.Services.AddScoped<IFileStorage, LocalFileStorage>();
Ensure .gitignore ignores any local upload directories inside or near the workspace:

Code snippet
# Uploaded files / storage directories
uploads/
AppUploads/
RestaurantUploads/
*.upload
2, 3, 4, 5, 6 & 8. Menu Item Photo Upload, Validation Catalogue, Signature Check, Stream Rewind, GUID Naming, 201 Created, and Replacement Cleanup
Domain & Error Catalogue
C#
namespace RestaurantApi.Photos;

public static class PhotoErrorCodes
{
    public const string MissingFile = "PHOTO_FILE_MISSING";
    public const string FileTooLarge = "PHOTO_SIZE_EXCEEDED";
    public const string InvalidExtension = "PHOTO_EXTENSION_NOT_ALLOWED";
    public const string InvalidContentType = "PHOTO_CONTENT_TYPE_INVALID";
    public const string InvalidSignature = "PHOTO_SIGNATURE_MISMATCH";
    public const string MenuItemNotFound = "MENU_ITEM_NOT_FOUND";
    public const string ForbiddenRestaurant = "MENU_ITEM_FORBIDDEN_RESTAURANT";
}

public sealed record ApiErrorResponse(string Code, string Message);

public sealed record MenuPhotoUploadResponse(
    Guid MenuItemId,
    string StoredFileName,
    string OriginalFileName,
    string ContentType,
    long SizeBytes,
    string Url);

public sealed class MenuItemRecord
{
    public Guid Id { get; init; }
    public Guid RestaurantId { get; init; }
    public string Name { get; set; } = string.Empty;
    public string? PhotoRelativePath { get; set; }
    public string? PhotoStoredFileName { get; set; }
    public string? PhotoOriginalFileName { get; set; }
    public string? PhotoContentType { get; set; }
    public long? PhotoSizeBytes { get; set; }
}
File Validator (Size, Allow-List Extension, Content-Type, and Magic Bytes)
C#
namespace RestaurantApi.Photos;

public sealed record PhotoValidationResult(bool IsValid, string? ErrorCode, string? ErrorMessage)
{
    public static PhotoValidationResult Ok() => new(true, null, null);
    public static PhotoValidationResult Fail(string code, string message) => new(false, code, message);
}

public static class ImageUploadValidator
{
    public const long MaxBytes = 5 * 1024 * 1024; // 5 MB

    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".webp"
    };

    private static readonly Dictionary<string, string[]> ExtensionToContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".jpg"] = ["image/jpeg"],
        [".jpeg"] = ["image/jpeg"],
        [".png"] = ["image/png"],
        [".webp"] = ["image/webp"]
    };

    public static async Task<PhotoValidationResult> ValidateAsync(
        IFormFile? file,
        CancellationToken cancellationToken = default)
    {
        if (file is null || file.Length == 0)
        {
            return PhotoValidationResult.Fail(PhotoErrorCodes.MissingFile, "A photo file is required.");
        }

        if (file.Length > MaxBytes)
        {
            return PhotoValidationResult.Fail(
                PhotoErrorCodes.FileTooLarge,
                $"Photo exceeds the maximum allowed size of {MaxBytes} bytes (5 MB).");
        }

        var extension = Path.GetExtension(file.FileName);
        if (string.IsNullOrWhiteSpace(extension) || !AllowedExtensions.Contains(extension))
        {
            return PhotoValidationResult.Fail(
                PhotoErrorCodes.InvalidExtension,
                "File extension is not allowed. Permitted extensions: .jpg, .jpeg, .png, .webp.");
        }

        var declaredType = file.ContentType?.Split(';')[0].Trim();
        if (string.IsNullOrWhiteSpace(declaredType) ||
            !ExtensionToContentTypes.TryGetValue(extension, out var validTypes) ||
            !validTypes.Contains(declaredType, StringComparer.OrdinalIgnoreCase))
        {
            return PhotoValidationResult.Fail(
                PhotoErrorCodes.InvalidContentType,
                $"Declared content type '{file.ContentType}' does not match extension '{extension}'.");
        }

        await using var stream = file.OpenReadStream();
        var hasValidSignature = await HasValidImageSignatureAsync(stream, extension, cancellationToken);

        // Rewind stream back to 0 so downstream readers/SaveAsync read from the beginning
        if (stream.CanSeek)
        {
            stream.Position = 0;
        }

        if (!hasValidSignature)
        {
            return PhotoValidationResult.Fail(
                PhotoErrorCodes.InvalidSignature,
                "File contents do not match a valid image header signature.");
        }

        return PhotoValidationResult.Ok();
    }

    private static async Task<bool> HasValidImageSignatureAsync(
        Stream stream,
        string extension,
        CancellationToken cancellationToken)
    {
        var header = new byte[12];
        var bytesRead = await stream.ReadAtLeastAsync(header.AsMemory(0, header.Length), minimumBytes: 3, throwOnEndOfStream: false, cancellationToken);

        return extension.ToLowerInvariant() switch
        {
            // JPEG starts with FF D8 FF
            ".jpg" or ".jpeg" => bytesRead >= 3 &&
                                 header[0] == 0xFF &&
                                 header[1] == 0xD8 &&
                                 header[2] == 0xFF,

            // PNG starts with 89 50 4E 47 0D 0A 1A 0A
            ".png" => bytesRead >= 8 &&
                      header[0] == 0x89 &&
                      header[1] == 0x50 &&
                      header[2] == 0x4E &&
                      header[3] == 0x47 &&
                      header[4] == 0x0D &&
                      header[5] == 0x0A &&
                      header[6] == 0x1A &&
                      header[7] == 0x0A,

            // WEBP starts with "RIFF" (0..3) and "WEBP" (8..11)
            ".webp" => bytesRead >= 12 &&
                       header[0] == (byte)'R' &&
                       header[1] == (byte)'I' &&
                       header[2] == (byte)'F' &&
                       header[3] == (byte)'F' &&
                       header[8] == (byte)'W' &&
                       header[9] == (byte)'E' &&
                       header[10] == (byte)'B' &&
                       header[11] == (byte)'P',

            _ => false
        };
    }
}
Step 4 & Step 5 Observations
Step 4 — Renamed .txt file uploaded as .jpg vs. real .jpg:

Uploading a plain text file renamed to notes.jpg (with Content-Type: image/jpeg) passes the extension and declared content-type checks, then fails HasValidImageSignatureAsync because its first bytes are ASCII text (e.g., 48 65 6C 6C... for "Hell...") rather than FF D8 FF. The endpoint returns 400 Bad Request with code PHOTO_SIGNATURE_MISMATCH.

Uploading a genuine JPEG starting with FF D8 FF passes all checks and returns 201 Created with a Location header pointing to /api/v1/menu-items/{id}/photo.

Step 5 — Omitting the stream rewind (stream.Position = 0) after reading the header:

What you see when opening the stored file: The signature check reads the first few bytes (or buffer) from the stream, advancing stream.Position forward. When SaveAsync copies the stream without rewinding Position to 0, the saved file is truncated at the start—missing its initial header/bytes (and potentially 0 bytes if the validator read to the end). Image viewers fail to decode it or render a corrupted/shifted image, and opening it in a hex editor shows the leading bytes (such as FF D8 FF on a JPEG) missing.

Fix: Reset stream.Position = 0 after reading header bytes (as shown in ImageUploadValidator.ValidateAsync and LocalFileStorage.SaveAsync).

Menu Items Controller (Upload, Replacement Cleanup, and Public Cached Read)
C#
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;
using RestaurantApi.Photos;
using RestaurantApi.Storage;

namespace RestaurantApi.Controllers;

[ApiController]
[Route("api/v1/menu-items")]
public sealed class MenuItemPhotosController : ControllerBase
{
    private readonly IFileStorage _fileStorage;

    // Replace with your DbContext / repository in production
    private static readonly Dictionary<Guid, MenuItemRecord> MenuItems = new();

    public MenuItemPhotosController(IFileStorage fileStorage)
    {
        _fileStorage = fileStorage;
    }

    [HttpPost("{id:guid}/photo")]
    [Authorize(Roles = "RestaurantOwner")]
    [RequestSizeLimit(ImageUploadValidator.MaxBytes)]
    [Consumes("multipart/form-data")]
    [ProducesResponseType(typeof(MenuPhotoUploadResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status413PayloadTooLarge)]
    public async Task<IActionResult> UploadPhoto(
        [FromRoute] Guid id,
        IFormFile? file,
        CancellationToken cancellationToken)
    {
        if (!MenuItems.TryGetValue(id, out var menuItem))
        {
            return NotFound(new ApiErrorResponse(PhotoErrorCodes.MenuItemNotFound, "Menu item was not found."));
        }

        var restaurantClaim = User.FindFirstValue("restaurant_id");
        if (!Guid.TryParse(restaurantClaim, out var callerRestaurantId) || callerRestaurantId != menuItem.RestaurantId)
        {
            return StatusCode(
                StatusCodes.Status403Forbidden,
                new ApiErrorResponse(PhotoErrorCodes.ForbiddenRestaurant, "You do not own this menu item."));
        }

        var validation = await ImageUploadValidator.ValidateAsync(file, cancellationToken);
        if (!validation.IsValid)
        {
            var statusCode = validation.ErrorCode == PhotoErrorCodes.FileTooLarge
                ? StatusCodes.Status413PayloadTooLarge
                : StatusCodes.Status400BadRequest;

            return StatusCode(statusCode, new ApiErrorResponse(validation.ErrorCode!, validation.ErrorMessage!));
        }

        var previousRelativePath = menuItem.PhotoRelativePath;

        await using var uploadStream = file!.OpenReadStream();
        var stored = await _fileStorage.SaveAsync(
            uploadStream,
            file.FileName,
            file.ContentType,
            subFolder: $"menu-items/{menuItem.RestaurantId}",
            cancellationToken: cancellationToken);

        menuItem.PhotoRelativePath = stored.RelativePath;
        menuItem.PhotoStoredFileName = stored.StoredFileName;
        menuItem.PhotoOriginalFileName = stored.OriginalFileName;
        menuItem.PhotoContentType = stored.ContentType;
        menuItem.PhotoSizeBytes = stored.SizeBytes;

        // Delete the previous file on replacement so only the latest file remains on disk
        if (!string.IsNullOrWhiteSpace(previousRelativePath) &&
            !string.Equals(previousRelativePath, stored.RelativePath, StringComparison.OrdinalIgnoreCase))
        {
            await _fileStorage.DeleteIfExistsAsync(previousRelativePath, cancellationToken);
        }

        var readUrl = Url.Action(nameof(GetPhoto), new { id = menuItem.Id })
            ?? $"/api/v1/menu-items/{menuItem.Id}/photo";

        var payload = new MenuPhotoUploadResponse(
            MenuItemId: menuItem.Id,
            StoredFileName: stored.StoredFileName,
            OriginalFileName: stored.OriginalFileName,
            ContentType: stored.ContentType,
            SizeBytes: stored.SizeBytes,
            Url: readUrl);

        return Created(readUrl, payload);
    }

    [HttpGet("{id:guid}/photo")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetPhoto([FromRoute] Guid id, CancellationToken cancellationToken)
    {
        if (!MenuItems.TryGetValue(id, out var menuItem) || string.IsNullOrWhiteSpace(menuItem.PhotoRelativePath))
        {
            return NotFound();
        }

        var opened = await _fileStorage.OpenReadAsync(menuItem.PhotoRelativePath, cancellationToken);
        if (opened is null)
        {
            return NotFound();
        }

        Response.Headers[HeaderNames.CacheControl] = "public, max-age=86400";
        return File(opened.Value.Stream, menuItem.PhotoContentType ?? opened.Value.ContentType);
    }
}
When you upload three times to the same menu item (POST /api/v1/menu-items/{id}/photo):

Upload #1 creates menu-items/{restaurantId}/{guid1}.jpg.

Upload #2 creates menu-items/{restaurantId}/{guid2}.jpg and deletes {guid1}.jpg.

Upload #3 creates menu-items/{restaurantId}/{guid3}.jpg and deletes {guid2}.jpg.

Only {guid3}.jpg remains in menu-items/{restaurantId}/ on disk.

7. Courier Confirmation Upload & Read Endpoints (Cache-Control: private, no-store)
Delivery proof/confirmation photos are sensitive operational records and must never be cached in shared proxies or persistent browser caches (private, no-store).

C#
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;
using RestaurantApi.Photos;
using RestaurantApi.Storage;

namespace RestaurantApi.Controllers;

public sealed record CourierConfirmationUploadResponse(
    Guid DeliveryId,
    string StoredFileName,
    string OriginalFileName,
    string ContentType,
    long SizeBytes,
    string Url);

[ApiController]
[Route("api/v1/deliveries/{deliveryId:guid}/confirmation")]
[Authorize]
public sealed class CourierConfirmationController : ControllerBase
{
    private readonly IFileStorage _fileStorage;

    // Replace with your DbContext / repository in production
    private static readonly Dictionary<Guid, string> ConfirmationPaths = new();
    private static readonly Dictionary<Guid, string> ConfirmationContentTypes = new();

    public CourierConfirmationController(IFileStorage fileStorage)
    {
        _fileStorage = fileStorage;
    }

    [HttpPost]
    [RequestSizeLimit(ImageUploadValidator.MaxBytes)]
    [Consumes("multipart/form-data")]
    [ProducesResponseType(typeof(CourierConfirmationUploadResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status413PayloadTooLarge)]
    public async Task<IActionResult> UploadConfirmation(
        [FromRoute] Guid deliveryId,
        IFormFile? file,
        CancellationToken cancellationToken)
    {
        Response.Headers[HeaderNames.CacheControl] = "private, no-store";

        var validation = await ImageUploadValidator.ValidateAsync(file, cancellationToken);
        if (!validation.IsValid)
        {
            var statusCode = validation.ErrorCode == PhotoErrorCodes.FileTooLarge
                ? StatusCodes.Status413PayloadTooLarge
                : StatusCodes.Status400BadRequest;

            return StatusCode(statusCode, new ApiErrorResponse(validation.ErrorCode!, validation.ErrorMessage!));
        }

        ConfirmationPaths.TryGetValue(deliveryId, out var previousPath);

        await using var stream = file!.OpenReadStream();
        var stored = await _fileStorage.SaveAsync(
            stream,
            file.FileName,
            file.ContentType,
            subFolder: $"courier-confirmations/{deliveryId}",
            cancellationToken: cancellationToken);

        ConfirmationPaths[deliveryId] = stored.RelativePath;
        ConfirmationContentTypes[deliveryId] = stored.ContentType;

        if (!string.IsNullOrWhiteSpace(previousPath))
        {
            await _fileStorage.DeleteIfExistsAsync(previousPath, cancellationToken);
        }

        var readUrl = Url.Action(nameof(GetConfirmation), new { deliveryId })
            ?? $"/api/v1/deliveries/{deliveryId}/confirmation";

        return Created(readUrl, new CourierConfirmationUploadResponse(
            DeliveryId: deliveryId,
            StoredFileName: stored.StoredFileName,
            OriginalFileName: stored.OriginalFileName,
            ContentType: stored.ContentType,
            SizeBytes: stored.SizeBytes,
            Url: readUrl));
    }

    [HttpGet]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetConfirmation(
        [FromRoute] Guid deliveryId,
        CancellationToken cancellationToken)
    {
        Response.Headers[HeaderNames.CacheControl] = "private, no-store";
        Response.Headers[HeaderNames.Pragma] = "no-cache";

        if (!ConfirmationPaths.TryGetValue(deliveryId, out var relativePath))
        {
            return NotFound();
        }

        var opened = await _fileStorage.OpenReadAsync(relativePath, cancellationToken);
        if (opened is null)
        {
            return NotFound();
        }

        var contentType = ConfirmationContentTypes.TryGetValue(deliveryId, out var ct)
            ? ct
            : opened.Value.ContentType;

        return File(opened.Value.Stream, contentType);
    }
}