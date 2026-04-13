using HubData.Application.Models;

namespace HubData.Application.Abstractions;

public interface IAccessGrantTokenService
{
    Task<string> CreateTokenAsync(AccessGrantRecord grant, CancellationToken cancellationToken);
    Task<AccessGrantTokenPayload> ValidateTokenAsync(string token, CancellationToken cancellationToken);
}

public abstract class AccessGrantTokenServiceBase : IAccessGrantTokenService
{
    public abstract Task<string> CreateTokenAsync(AccessGrantRecord grant, CancellationToken cancellationToken);
    public abstract Task<AccessGrantTokenPayload> ValidateTokenAsync(string token, CancellationToken cancellationToken);
}
