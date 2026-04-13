namespace HubData.Application.Abstractions;

public interface ISecretsClient
{
    Task<string?> GetSecretAsync(string secretName, CancellationToken cancellationToken);
}

public abstract class SecretsClientBase : ISecretsClient
{
    public abstract Task<string?> GetSecretAsync(string secretName, CancellationToken cancellationToken);
}
