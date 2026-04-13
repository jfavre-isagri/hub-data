namespace HubData.Application.Abstractions;

public interface IIdentityAdministrationClient
{
    Task EnsureServiceAccountAsync(ServiceAccountBootstrapRequest request, CancellationToken cancellationToken);
}

public abstract class IdentityAdministrationClientBase : IIdentityAdministrationClient
{
    public abstract Task EnsureServiceAccountAsync(ServiceAccountBootstrapRequest request, CancellationToken cancellationToken);
}

public sealed record ServiceAccountBootstrapRequest(string ClientId, string? ClientSecret, string TenantCode, IReadOnlyDictionary<string, string> Attributes);
