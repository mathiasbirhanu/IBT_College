using AddisEats.Api.Services;
using Microsoft.Extensions.Options;

namespace AddisEats.Api.Notifications.Channels;

/// <summary>
/// Development email sender: writes RFC 822 .eml files to the configured
/// notification output directory, which must sit outside the application,
/// web, and repository roots so nothing lands in source control.
/// </summary>
public sealed class FileEmailSender : IEmailSender
{
    private readonly string _outputDirectory;

    public FileEmailSender(IOptions<NotificationOptions> options, IWebHostEnvironment environment)
    {
        var outputDirectory = options.Value.FileOutputDirectory;
        if (string.IsNullOrWhiteSpace(outputDirectory))
        {
            throw new InvalidOperationException("Notifications:FileOutputDirectory is not configured.");
        }

        RepositoryPathGuard.EnsureOutsideRepositoryRoots(
            outputDirectory,
            environment.ContentRootPath,
            environment.WebRootPath);
        _outputDirectory = Path.GetFullPath(outputDirectory);
    }

    public async Task<EmailSendResult> SendAsync(
        EmailMessage message,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            Directory.CreateDirectory(_outputDirectory);
            var fileName = $"{DateTimeOffset.UtcNow:yyyyMMddTHHmmssfff}-{Guid.NewGuid():N}.eml";
            var fullPath = Path.Combine(_outputDirectory, fileName);
            var content = EmailMimeComposer.Compose(message, DateTimeOffset.UtcNow, Guid.NewGuid());
            await File.WriteAllTextAsync(fullPath, content, cancellationToken);
            return EmailSendResult.Successful();
        }
        catch (IOException)
        {
            return EmailSendResult.Failed("email file write failed");
        }
        catch (UnauthorizedAccessException)
        {
            return EmailSendResult.Failed("email file write denied");
        }
    }
}
