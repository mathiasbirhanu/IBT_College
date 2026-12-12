using System.Security.Cryptography;
using System.Text;
using AddisEats.Api.Models;
using AddisEats.Api.Models.Complaints;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace AddisEats.Api.Services.ComplaintServices;

public sealed class CachingAiClient : IAiClient
{
    private readonly IAiClient _inner;
    private readonly IMemoryCache _cache;
    private readonly ComplaintAiOptions _options;
    private readonly ILogger<CachingAiClient> _logger;

    public CachingAiClient(
        IAiClient inner,
        IMemoryCache cache,
        IOptions<ComplaintAiOptions> options,
        ILogger<CachingAiClient> logger)
    {
        _inner = inner;
        _cache = cache;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<Result<Classification>> ClassifyComplaintAsync(
        string scrubbedComplaintText,
        CancellationToken cancellationToken = default)
    {
        var hash = ComputeSha256(scrubbedComplaintText);
        var cacheKey = $"complaint:classification:{hash}";

        if (_cache.TryGetValue(cacheKey, out Classification? cached) && cached is not null)
        {
            _logger.LogInformation("Complaint classification cache hit for hash {ContentHash}", hash);
            return Result<Classification>.Success(cached);
        }

        _logger.LogInformation("Complaint classification cache miss for hash {ContentHash}", hash);
        var result = await _inner.ClassifyComplaintAsync(scrubbedComplaintText, cancellationToken);

        // Cache successes only; never cache failures
        if (result.IsSuccess && result.Value is not null)
        {
            var ttl = TimeSpan.FromMinutes(_options.CacheTtlMinutes > 0 ? _options.CacheTtlMinutes : 360);
            _cache.Set(cacheKey, result.Value, ttl);
        }

        return result;
    }

    private static string ComputeSha256(string text)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(text));
        return Convert.ToHexString(bytes);
    }
}
