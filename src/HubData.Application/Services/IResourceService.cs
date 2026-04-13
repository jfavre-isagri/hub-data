using HubData.Application.Models;

namespace HubData.Application.Services;

public interface IResourceService
{
    Task<StoredResourceResult> StoreAsync(StoreResourceCommand command, CancellationToken cancellationToken);
    Task<CreateAccessGrantResult> CreateAccessGrantAsync(CreateAccessGrantCommand command, CancellationToken cancellationToken);
    Task<DownloadResourceResult> DownloadAsync(string accessGrantToken, CancellationToken cancellationToken);
    Task DeleteAsync(string tenantId, string resourceId, CancellationToken cancellationToken);
}
