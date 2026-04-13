using HubData.Infrastructure.Options;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace HubData.Infrastructure.HealthChecks;

public sealed class KeycloakHealthCheck : IHealthCheck
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly KeycloakAdminOptions _options;

    public KeycloakHealthCheck(IHttpClientFactory httpClientFactory, IOptions<KeycloakAdminOptions> options)
    {
        _httpClientFactory = httpClientFactory;
        _options = options.Value;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        if (!_options.Enabled)
        {
            return HealthCheckResult.Healthy("Keycloak bootstrap is disabled.");
        }

        try
        {
            var client = _httpClientFactory.CreateClient("keycloak-health");
            using var response = await client.GetAsync($"{_options.BaseUrl.TrimEnd('/')}/health/ready", cancellationToken);
            return response.IsSuccessStatusCode
                ? HealthCheckResult.Healthy("Keycloak is reachable.")
                : HealthCheckResult.Degraded($"Keycloak returned status {(int)response.StatusCode}.");
        }
        catch (Exception exception)
        {
            return HealthCheckResult.Unhealthy("Keycloak is unreachable.", exception);
        }
    }
}
