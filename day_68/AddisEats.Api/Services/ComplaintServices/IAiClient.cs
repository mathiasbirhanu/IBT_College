using AddisEats.Api.Models;
using AddisEats.Api.Models.Complaints;

namespace AddisEats.Api.Services.ComplaintServices;

public interface IAiClient
{
    Task<Result<Classification>> ClassifyComplaintAsync(
        string scrubbedComplaintText,
        CancellationToken cancellationToken = default);
}
