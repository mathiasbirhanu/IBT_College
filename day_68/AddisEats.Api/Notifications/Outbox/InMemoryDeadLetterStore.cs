using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace AddisEats.Api.Notifications.Outbox;

public sealed record DeadLetterRecord(
    string IdempotencyKey,
    string EventName,
    NotificationChannel Channel,
    NotificationCategory Category,
    Guid RecipientUserId,
    string RecipientAddress,
    string Subject,
    int AttemptCount,
    DateTimeOffset FirstQueuedAtUtc,
    DateTimeOffset DeadLetteredAtUtc,
    string LastError);

/// <summary>
/// Store for notifications that exhausted every send attempt. Idempotency keys
/// remain reserved here so a re-raised event cannot duplicate a message that
/// already failed permanently. Records are mirrored as JSON files under the
/// notification output directory, outside the repository root.
/// </summary>
public interface IDeadLetterStore
{
    bool Contains(string idempotencyKey);

    void Add(DeadLetterRecord record, OutboxMessage sourceMessage);

    IReadOnlyList<DeadLetterRecord> GetAll();
}

public sealed class InMemoryDeadLetterStore : IDeadLetterStore
{
    private readonly ConcurrentDictionary<string, DeadLetterRecord> _records =
        new(StringComparer.Ordinal);

    private readonly string? _fileMirrorDirectory;

    public InMemoryDeadLetterStore(IOptions<NotificationOptions> options)
    {
        var outputDirectory = options.Value.FileOutputDirectory;
        _fileMirrorDirectory = string.IsNullOrWhiteSpace(outputDirectory)
            ? null
            : Path.Combine(outputDirectory, "dead-letters");
    }

    public bool Contains(string idempotencyKey) =>
        _records.ContainsKey(idempotencyKey);

    public void Add(DeadLetterRecord record, OutboxMessage sourceMessage)
    {
        if (!_records.TryAdd(record.IdempotencyKey, record))
        {
            return;
        }

        MirrorToFile(record, sourceMessage);
    }

    public IReadOnlyList<DeadLetterRecord> GetAll() =>
        _records.Values
            .OrderBy(record => record.DeadLetteredAtUtc)
            .ToArray();

    private void MirrorToFile(DeadLetterRecord record, OutboxMessage sourceMessage)
    {
        if (_fileMirrorDirectory is null)
        {
            return;
        }

        try
        {
            Directory.CreateDirectory(_fileMirrorDirectory);
            var safeKey = record.IdempotencyKey
                .Replace(':', '-')
                .Replace('/', '-')
                .Replace('\\', '-');
            var path = Path.Combine(
                _fileMirrorDirectory,
                $"{record.DeadLetteredAtUtc:yyyyMMddTHHmmssfff}-{safeKey}.json");
            var payload = JsonSerializer.Serialize(new
            {
                record.IdempotencyKey,
                record.EventName,
                Channel = record.Channel.ToString(),
                Category = record.Category.ToString(),
                record.RecipientUserId,
                record.RecipientAddress,
                record.Subject,
                record.AttemptCount,
                record.FirstQueuedAtUtc,
                record.DeadLetteredAtUtc,
                record.LastError,
                TextBody = sourceMessage.TextBody
            });
            File.WriteAllText(path, payload, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }
        catch (IOException)
        {
            // The in-memory table remains authoritative; a mirror write failure
            // must never crash the dispatcher. Retry pressure is unchanged.
        }
    }
}
