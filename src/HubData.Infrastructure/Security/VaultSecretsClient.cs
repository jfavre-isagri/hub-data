using HubData.Application.Abstractions;
using HubData.Infrastructure.Options;
using Microsoft.Extensions.Options;
using VaultSharp;
using VaultSharp.V1.AuthMethods.Token;

namespace HubData.Infrastructure.Security;

public sealed class VaultSecretsClient : SecretsClientBase
{
    private readonly IVaultClient _vaultClient;
    private readonly VaultOptions _options;

    public VaultSecretsClient(IOptions<VaultOptions> options)
    {
        _options = options.Value;
        var authMethod = new TokenAuthMethodInfo(_options.Token);
        _vaultClient = new VaultClient(new VaultClientSettings(_options.VaultAddress, authMethod));
    }

    public override async Task<string?> GetSecretAsync(string secretName, CancellationToken cancellationToken)
    {
        var secretPath = $"{_options.PathPrefix}/{secretName}";
        var response = await _vaultClient.V1.Secrets.KeyValue.V2.ReadSecretAsync(secretPath, _options.MountPoint, cancellationToken: cancellationToken);
        return response.Data.Data.TryGetValue("value", out var value) ? value?.ToString() : null;
    }
}
