using AddisEats.Api.Services;
using Microsoft.Extensions.Options;

namespace AddisEats.Api.Notifications.Channels;

/// <summary>
/// Development SMS sender: writes message files to the configured notification
/// output directory (outside the repository root) so order-lifecycle SMS can be
/// inspected locally without a paid gateway.
/// </summary>
public sealed class FileSmsSender : ISmsSender
{
    private readonly string _outputDirectory;

    public FileSmsSender(IOptions<NotificationOptions> options, IWebHostEnvironment environment)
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

    public async Task<SmsSendResult> SendAsync(
        SmsMessage message,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            Directory.CreateDirectory(_outputDirectory);
            var fileName = $"{DateTimeOffset.UtcNow:yyyyMMddTHHmmssfff}-{Guid.NewGuid():N}.sms";
            var fullPath = Path.Combine(_outputDirectory, fileName);
            var content = $"To: {message.ToPhoneNumber}\r\nDate: {DateTimeOffset.UtcNow:O}\r\n\r\n{message.Text}\r\n";
            await File.WriteAllTextAsync(fullPath, content, cancellationToken);
            return SmsSendResult.Successful();
        }
        catch (IOException)
        {
            return SmsSendResult.Failed("sms file write failed");
        }
        catch (UnauthorizedAccessException)
        {
            return SmsSendResult.Failed("sms file write denied");
        }
    }
}
