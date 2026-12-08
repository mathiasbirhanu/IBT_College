namespace AddisEats.Api.Notifications;

/// <summary>
/// Configuration for the notification pipeline. Provider credentials (SMTP host,
/// username, password) must be provided through User Secrets or a protected
/// environment-backed provider and are never stored in appsettings or source
/// control. The file output directory defaults to the local application-data
/// folder, outside the repository root.
/// </summary>
public sealed class NotificationOptions
{
    public EmailNotificationOptions Email { get; set; } = new();

    /// <summary>Directory where the development file senders write .eml and .sms artifacts.</summary>
    public string? FileOutputDirectory { get; set; }

    /// <summary>Total send attempts per notification before it is dead-lettered. The initial send counts as attempt one.</summary>
    public int MaxAttempts { get; set; } = 5;

    /// <summary>Base delay for exponential backoff; delay before attempt N is Base * 2^(N-1).</summary>
    public int RetryBaseDelaySeconds { get; set; } = 30;

    /// <summary>Poll interval for the domain event worker.</summary>
    public int EventWorkerPollDelayMilliseconds { get; set; } = 200;

    /// <summary>Poll interval for the outbox dispatcher.</summary>
    public int DispatcherPollDelayMilliseconds { get; set; } = 1000;
}

public sealed class EmailNotificationOptions
{
    /// <summary>Envelope display name; contains no personal data.</summary>
    public string FromName { get; set; } = "Addis Eats";

    /// <summary>Envelope from address; reserved example domain, not a real mailbox.</summary>
    public string FromAddress { get; set; } = "no-reply@addiseats.example";

    /// <summary>File writes development artifacts to disk; Smtp sends through the configured provider.</summary>
    public string SenderMode { get; set; } = "File";

    public SmtpNotificationOptions Smtp { get; set; } = new();
}

/// <summary>Credentials are read from User Secrets only; never commit values here.</summary>
public sealed class SmtpNotificationOptions
{
    public string? Host { get; set; }

    public int Port { get; set; } = 587;

    public string? Username { get; set; }

    public string? Password { get; set; }
}
