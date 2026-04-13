using HubData.Application.Abstractions;

namespace HubData.Infrastructure.Security;

public sealed class EnvironmentSecretsClient : SecretsClientBase
{
    public override Task<string?> GetSecretAsync(string secretName, CancellationToken cancellationToken)
    {
        var normalized = secretName.Replace('-', '_').ToUpperInvariant();
        return Task.FromResult(Environment.GetEnvironmentVariable(normalized));
    }
}
