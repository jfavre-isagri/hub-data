using HubData.Application.Abstractions;
using HubData.Infrastructure.Options;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace HubData.Infrastructure.Identity;

public sealed class IdentityBootstrapHostedService : IHostedService
{
    private readonly IIdentityAdministrationClient _identityAdministrationClient;
    private readonly IOptions<KeycloakAdminOptions> _options;
    private readonly ILogger<IdentityBootstrapHostedService> _logger;

    public IdentityBootstrapHostedService(
        IIdentityAdministrationClient identityAdministrationClient,
        IOptions<KeycloakAdminOptions> options,
        ILogger<IdentityBootstrapHostedService> logger)
    {
        _identityAdministrationClient = identityAdministrationClient;
        _options = options;
        _logger = logger;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var options = _options.Value;
        if (!options.Enabled)
        {
            _logger.LogInformation("Keycloak bootstrap is disabled.");
            return;
        }

        try
        {
            await _identityAdministrationClient.EnsureServiceAccountAsync(
                new ServiceAccountBootstrapRequest(
                    options.BootstrapClientId,
                    options.BootstrapClientSecret,
                    options.TenantCode,
                    new Dictionary<string, string>
                    {
                        ["tenant_code"] = options.TenantCode,
                        ["owner"] = "hub-data-bootstrap"
                    }),
                cancellationToken);

            _logger.LogInformation("Service account {ClientId} verified in Keycloak realm {Realm}.", options.BootstrapClientId, options.Realm);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Unable to bootstrap the Keycloak service account.");
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
