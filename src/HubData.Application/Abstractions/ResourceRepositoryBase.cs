using HubData.Application.Models;

namespace HubData.Application.Abstractions;

public interface IResourceRepository
{
    Task AddResourceAsync(ResourceRecord resource, CancellationToken cancellationToken);
    Task<ResourceRecord?> GetResourceAsync(string tenantId, string resourceId, CancellationToken cancellationToken);
    Task<IEnumerable<ResourceRecord>> ListResourcesAsync(string tenantId, CancellationToken cancellationToken);
    Task DeleteResourceAsync(string tenantId, string resourceId, CancellationToken cancellationToken);
    Task AddAccessGrantAsync(AccessGrantRecord grant, CancellationToken cancellationToken);
    Task<AccessGrantRecord?> ConsumeAccessGrantAsync(string grantId, DateTimeOffset now, CancellationToken cancellationToken);
    Task<IEnumerable<AccessGrantRecord>> ListAccessGrantsAsync(string tenantId, string resourceId, CancellationToken cancellationToken);
    Task RevokeOutstandingAccessGrantsAsync(string tenantId, string resourceId, CancellationToken cancellationToken);
}

public abstract class ResourceRepositoryBase : IResourceRepository
{
    public abstract Task AddResourceAsync(ResourceRecord resource, CancellationToken cancellationToken);
    public abstract Task<ResourceRecord?> GetResourceAsync(string tenantId, string resourceId, CancellationToken cancellationToken);
    public abstract Task<IEnumerable<ResourceRecord>> ListResourcesAsync(string tenantId, CancellationToken cancellationToken);
    public abstract Task DeleteResourceAsync(string tenantId, string resourceId, CancellationToken cancellationToken);
    public abstract Task AddAccessGrantAsync(AccessGrantRecord grant, CancellationToken cancellationToken);
    public abstract Task<AccessGrantRecord?> ConsumeAccessGrantAsync(string grantId, DateTimeOffset now, CancellationToken cancellationToken);
    public abstract Task<IEnumerable<AccessGrantRecord>> ListAccessGrantsAsync(string tenantId, string resourceId, CancellationToken cancellationToken);
    public abstract Task RevokeOutstandingAccessGrantsAsync(string tenantId, string resourceId, CancellationToken cancellationToken);
}
