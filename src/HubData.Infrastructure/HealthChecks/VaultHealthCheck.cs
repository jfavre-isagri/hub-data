using HubData.Infrastructure.Options;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace HubData.Infrastructure.HealthChecks;

public sealed class VaultHealthCheck : IHealthCheck
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly VaultOptions _options;

    public VaultHealthCheck(IHttpClientFactory httpClientFactory, IOptions<VaultOptions> options)
    {
        _httpClientFactory = httpClientFactory;
        _options = options.Value;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        if (!_options.Enabled)
        {
            return HealthCheckResult.Healthy("Vault is disabled.");
        }

        try
        {
            var client = _httpClientFactory.CreateClient("vault-health");
            using var response = await client.GetAsync($"{_options.VaultAddress.TrimEnd('/')}/v1/sys/health", cancellationToken);
            return response.IsSuccessStatusCode
                ? HealthCheckResult.Healthy("Vault is reachable.")
                : HealthCheckResult.Degraded($"Vault returned status {(int)response.StatusCode}.");
        }
        catch (Exception exception)
        {
            return HealthCheckResult.Unhealthy("Vault is unreachable.", exception);
        }
    }
}