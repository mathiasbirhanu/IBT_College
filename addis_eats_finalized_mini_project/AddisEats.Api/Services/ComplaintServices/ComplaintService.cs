using System.Collections.Concurrent;
using AddisEats.Api.Models;
using AddisEats.Api.Models.Complaints;
using Microsoft.Extensions.Options;

namespace AddisEats.Api.Services.ComplaintServices;

public interface IComplaintService
{
    Task<Result<ComplaintResponse>> SubmitComplaintAsync(
        int orderId,
        Guid customerUserId,
        string complaintText,
        CancellationToken cancellationToken = default);

    OrderComplaintRecord? GetById(Guid complaintId);
}

public sealed class ComplaintService : IComplaintService
{
    public const string DefaultQueue = "default-review";

    private readonly ConcurrentDictionary<Guid, OrderComplaintRecord> _complaints = new();
    private readonly IAiClient _aiClient;
    private readonly ComplaintAiOptions _options;
    private readonly ILogger<ComplaintService> _logger;

    public ComplaintService(
        IAiClient aiClient,
        IOptions<ComplaintAiOptions> options,
        ILogger<ComplaintService> logger)
    {
        _aiClient = aiClient;
        _options = options.Value;
        _logger = logger;
    }

    public OrderComplaintRecord? GetById(Guid complaintId) =>
        _complaints.TryGetValue(complaintId, out var record) ? record : null;

    public async Task<Result<ComplaintResponse>> SubmitComplaintAsync(
        int orderId,
        Guid customerUserId,
        string complaintText,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(complaintText) || complaintText.Length > 2000)
        {
            return Result<ComplaintResponse>.Failure(
                ApiErrorCatalog.ValidationFailed,
                "text",
                "Complaint text is required and must not exceed 2,000 characters.");
        }

        var complaintId = Guid.NewGuid();
        var createdAt = DateTimeOffset.UtcNow;

        var initialRecord = new OrderComplaintRecord(
            Id: complaintId,
            OrderId: orderId,
            CustomerUserId: customerUserId,
            RawText: complaintText,
            CreatedAt: createdAt,
            RoutingQueue: DefaultQueue,
            Category: null,
            Confidence: null,
            Summary: null,
            ClassificationStatusCode: null);

        // 1. Store complaint before contacting the model
        _complaints[complaintId] = initialRecord;

        // 2. If feature flag disables AI, make zero AI calls and keep default routing
        if (!_options.Enabled)
        {
            _complaints[complaintId] = initialRecord with
            {
                ClassificationStatusCode = ComplaintClassificationStatus.AiDisabled
            };

            return Result<ComplaintResponse>.Success(
                new ComplaintResponse(complaintId, orderId, "Received", createdAt));
        }

        // 3. Strip personal data before any AI call and log lengths only
        var scrubbedText = PiiScrubber.ScrubPersonalData(complaintText);
        _logger.LogInformation(
            "Scrubbed complaint text for order {OrderId}: lengthBefore={LengthBefore}, lengthAfter={LengthAfter}",
            orderId,
            complaintText.Length,
            scrubbedText.Length);

        // 4. Classify asynchronously after storing so 201 returns immediately
        _ = Task.Run(async () =>
        {
            try
            {
                var timeoutSeconds = _options.TimeoutSeconds > 0 ? _options.TimeoutSeconds : 10;
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSeconds));
                var result = await _aiClient.ClassifyComplaintAsync(scrubbedText, cts.Token);

                if (result.IsSuccess && result.Value is not null)
                {
                    var classification = result.Value;
                    var queue = $"complaints-{classification.Category.ToString().ToLowerInvariant()}";
                    var statusCode = classification.WasCoerced
                        ? ComplaintClassificationStatus.AiCoercedToOther
                        : null;

                    if (_complaints.TryGetValue(complaintId, out var current))
                    {
                        _complaints[complaintId] = current with
                        {
                            RoutingQueue = queue,
                            Category = classification.Category,
                            Confidence = classification.Confidence,
                            Summary = classification.Summary,
                            ClassificationStatusCode = statusCode
                        };
                    }
                }
                else
                {
                    if (_complaints.TryGetValue(complaintId, out var current))
                    {
                        _complaints[complaintId] = current with
                        {
                            RoutingQueue = DefaultQueue,
                            ClassificationStatusCode = result.ErrorCode ?? ComplaintClassificationStatus.AiProviderError
                        };
                    }
                }
            }
            catch (Exception)
            {
                _logger.LogWarning(
                    "Background complaint classification failed for complaint {ComplaintId}",
                    complaintId);
            }
        }, CancellationToken.None);

        return Result<ComplaintResponse>.Success(
            new ComplaintResponse(complaintId, orderId, "Received", createdAt));
    }
}
