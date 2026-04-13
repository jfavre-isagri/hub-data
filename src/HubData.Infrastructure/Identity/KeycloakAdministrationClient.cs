using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HubData.Application.Abstractions;
using HubData.Infrastructure.Options;
using Microsoft.Extensions.Options;

namespace HubData.Infrastructure.Identity;

public sealed class KeycloakAdministrationClient : IdentityAdministrationClientBase
{
    private readonly HttpClient _httpClient;
    private readonly KeycloakAdminOptions _options;

    public KeycloakAdministrationClient(HttpClient httpClient, IOptions<KeycloakAdminOptions> options)
    {
        _httpClient = httpClient;
        _options = options.Value;
    }

    public override async Task EnsureServiceAccountAsync(ServiceAccountBootstrapRequest request, CancellationToken cancellationToken)
    {
        if (!_options.Enabled)
        {
            return;
        }

        var accessToken = await GetAdminTokenAsync(cancellationToken);
        _httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        var existingClientId = await FindClientInternalIdAsync(request.ClientId, cancellationToken);
        if (!string.IsNullOrWhiteSpace(existingClientId))
        {
            return;
        }

        var payload = new
        {
            clientId = request.ClientId,
            enabled = true,
            publicClient = false,
            serviceAccountsEnabled = true,
            standardFlowEnabled = false,
            directAccessGrantsEnabled = false,
            secret = request.ClientSecret,
            protocol = "openid-connect",
            defaultClientScopes = new[] { "profile", "email", "roles" },
            attributes = request.Attributes
        };

        using var response = await _httpClient.PostAsJsonAsync($"/admin/realms/{_options.Realm}/clients", payload, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    private async Task<string> GetAdminTokenAsync(CancellationToken cancellationToken)
    {
        var form = new Dictionary<string, string>
        {
            ["grant_type"] = "password",
            ["client_id"] = _options.AdminClientId,
            ["username"] = _options.AdminUsername,
            ["password"] = _options.AdminPassword
        };

        if (!string.IsNullOrWhiteSpace(_options.AdminClientSecret))
        {
            form["client_secret"] = _options.AdminClientSecret;
        }

        using var response = await _httpClient.PostAsync($"/realms/{_options.AdminRealm}/protocol/openid-connect/token", new FormUrlEncodedContent(form), cancellationToken);
        response.EnsureSuccessStatusCode();

        using var document = JsonDocument.Parse(await response.Content.ReadAsStreamAsync(cancellationToken));
        return document.RootElement.GetProperty("access_token").GetString()
            ?? throw new InvalidOperationException("Unable to acquire Keycloak admin access token.");
    }

    private async Task<string?> FindClientInternalIdAsync(string clientId, CancellationToken cancellationToken)
    {
        using var response = await _httpClient.GetAsync($"/admin/realms/{_options.Realm}/clients?clientId={Uri.EscapeDataString(clientId)}", cancellationToken);
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStreamAsync(cancellationToken));

        foreach (var element in document.RootElement.EnumerateArray())
        {
            if (string.Equals(element.GetProperty("clientId").GetString(), clientId, StringComparison.Ordinal))
            {
                return element.GetProperty("id").GetString();
            }
        }

        return null;
    }
}
