namespace HubData.Application.Abstractions;

public interface IIdentityAdministrationClient
{
    Task EnsureServiceAccountAsync(ServiceAccountBootstrapRequest request, CancellationToken cancellationToken);
    Task<CreateTenantResultModel> CreateTenantAsync(CreateTenantRequestModel request, CancellationToken cancellationToken);
    Task DeleteTenantAsync(string tenantId, CancellationToken cancellationToken);
    Task<CreateUserResultModel> CreateUserAsync(CreateUserRequestModel request, CancellationToken cancellationToken);
    Task<AssignUserToTenantResultModel> AssignUserToTenantAsync(AssignUserToTenantRequestModel request, CancellationToken cancellationToken);
    Task<AccessTokenResultModel> IssueAccessTokenAsync(AccessTokenRequestModel request, CancellationToken cancellationToken);
    Task<RotateTenantClientSecretResultModel> RotateTenantClientSecretAsync(RotateTenantClientSecretRequestModel request, CancellationToken cancellationToken);
}

public abstract class IdentityAdministrationClientBase : IIdentityAdministrationClient
{
    public abstract Task EnsureServiceAccountAsync(ServiceAccountBootstrapRequest request, CancellationToken cancellationToken);
    public abstract Task<CreateTenantResultModel> CreateTenantAsync(CreateTenantRequestModel request, CancellationToken cancellationToken);
    public abstract Task DeleteTenantAsync(string tenantId, CancellationToken cancellationToken);
    public abstract Task<CreateUserResultModel> CreateUserAsync(CreateUserRequestModel request, CancellationToken cancellationToken);
    public abstract Task<AssignUserToTenantResultModel> AssignUserToTenantAsync(AssignUserToTenantRequestModel request, CancellationToken cancellationToken);
    public abstract Task<AccessTokenResultModel> IssueAccessTokenAsync(AccessTokenRequestModel request, CancellationToken cancellationToken);
    public abstract Task<RotateTenantClientSecretResultModel> RotateTenantClientSecretAsync(RotateTenantClientSecretRequestModel request, CancellationToken cancellationToken);
}

public sealed record ServiceAccountBootstrapRequest(string ClientId, string? ClientSecret, string TenantCode, IReadOnlyDictionary<string, string> Attributes);
