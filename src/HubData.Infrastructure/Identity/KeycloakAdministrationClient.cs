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

    public override async Task<CreateTenantUserResultModel> CreateTenantUserAsync(CreateTenantUserRequestModel request, CancellationToken cancellationToken)
    {
        ValidateTenantId(request.TenantId);
        ValidateRequired(request.Username, nameof(request.Username));
        ValidateRequired(request.Password, nameof(request.Password));

        EnsureFeatureEnabled();

        var clientId = BuildTenantClientId(request.TenantId);
        var clientSecret = string.IsNullOrWhiteSpace(request.ClientSecret) ? GenerateOpaqueSecret() : request.ClientSecret;

        var accessToken = await GetAdminTokenAsync(cancellationToken);
        _httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        var internalClientId = await EnsureTenantClientAsync(clientId, request.TenantId, clientSecret, cancellationToken);
        if (string.IsNullOrWhiteSpace(internalClientId))
        {
            throw new InvalidOperationException($"Unable to resolve tenant client '{clientId}'.");
        }

        var existingUserId = await FindUserIdAsync(request.Username, cancellationToken);
        if (!string.IsNullOrWhiteSpace(existingUserId))
        {
            throw new InvalidOperationException($"User '{request.Username}' already exists.");
        }

        var payload = new
        {
            username = request.Username,
            enabled = true,
            email = request.Email,
            firstName = request.FirstName,
            lastName = request.LastName,
            attributes = new Dictionary<string, string[]>
            {
                ["tenant_id"] = [request.TenantId]
            },
            credentials = new[]
            {
                new
                {
                    type = "password",
                    value = request.Password,
                    temporary = false
                }
            }
        };

        using var response = await _httpClient.PostAsJsonAsync($"/admin/realms/{_options.Realm}/users", payload, cancellationToken);
        if (response.StatusCode == System.Net.HttpStatusCode.Conflict)
        {
            throw new InvalidOperationException($"User '{request.Username}' already exists.");
        }

        response.EnsureSuccessStatusCode();

        var userId = await FindUserIdAsync(request.Username, cancellationToken)
            ?? throw new InvalidOperationException("Unable to resolve created Keycloak user.");

        return new CreateTenantUserResultModel(userId, request.TenantId, clientId);
    }

    public override async Task<AccessTokenResultModel> IssueAccessTokenAsync(AccessTokenRequestModel request, CancellationToken cancellationToken)
    {
        ValidateTenantId(request.TenantId);
        ValidateRequired(request.GrantType, nameof(request.GrantType));

        EnsureFeatureEnabled();

        var grantType = request.GrantType.Trim().ToLowerInvariant();
        if (grantType is not "password" and not "client_credentials")
        {
            throw new ArgumentException("Grant type must be either 'password' or 'client_credentials'.", nameof(request));
        }

        var form = new Dictionary<string, string>
        {
            ["grant_type"] = grantType,
            ["client_id"] = BuildTenantClientId(request.TenantId)
        };

        if (!string.IsNullOrWhiteSpace(request.ClientSecret))
        {
            form["client_secret"] = request.ClientSecret;
        }

        if (grantType == "password")
        {
            ValidateRequired(request.Username, nameof(request.Username));
            ValidateRequired(request.Password, nameof(request.Password));
            form["username"] = request.Username!;
            form["password"] = request.Password!;
        }

        using var response = await _httpClient.PostAsync(
            $"/realms/{_options.Realm}/protocol/openid-connect/token",
            new FormUrlEncodedContent(form),
            cancellationToken);

        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized || response.StatusCode == System.Net.HttpStatusCode.BadRequest)
        {
            throw new UnauthorizedAccessException("Invalid grant request or credentials.");
        }

        response.EnsureSuccessStatusCode();

        using var document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
        return new AccessTokenResultModel(
            document.RootElement.GetProperty("access_token").GetString() ?? throw new InvalidOperationException("Missing access token."),
            document.RootElement.GetProperty("token_type").GetString() ?? "Bearer",
            document.RootElement.GetProperty("expires_in").GetInt32(),
            document.RootElement.TryGetProperty("refresh_token", out var refreshToken) ? refreshToken.GetString() : null,
            document.RootElement.TryGetProperty("refresh_expires_in", out var refreshExpiresIn) ? refreshExpiresIn.GetInt32() : null,
            document.RootElement.TryGetProperty("scope", out var scope) ? scope.GetString() : null);
    }

    public override async Task<RotateTenantClientSecretResultModel> RotateTenantClientSecretAsync(RotateTenantClientSecretRequestModel request, CancellationToken cancellationToken)
    {
        ValidateTenantId(request.TenantId);
        EnsureFeatureEnabled();

        var clientId = BuildTenantClientId(request.TenantId);
        var accessToken = await GetAdminTokenAsync(cancellationToken);
        _httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        var internalClientId = await FindClientInternalIdAsync(clientId, cancellationToken);
        if (string.IsNullOrWhiteSpace(internalClientId))
        {
            throw new InvalidOperationException($"Tenant client '{clientId}' was not found.");
        }

        string resolvedSecret;
        if (string.IsNullOrWhiteSpace(request.NewSecret))
        {
            using var rotateResponse = await _httpClient.PostAsync($"/admin/realms/{_options.Realm}/clients/{internalClientId}/client-secret", content: null, cancellationToken);
            rotateResponse.EnsureSuccessStatusCode();
            using var rotateDocument = await JsonDocument.ParseAsync(await rotateResponse.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
            resolvedSecret = rotateDocument.RootElement.GetProperty("value").GetString()
                ?? throw new InvalidOperationException("Keycloak did not return a new client secret.");
        }
        else
        {
            resolvedSecret = request.NewSecret;
            var representation = await GetClientRepresentationAsync(internalClientId, cancellationToken);
            representation["secret"] = JsonSerializer.SerializeToElement(resolvedSecret);

            using var updateResponse = await _httpClient.PutAsJsonAsync(
                $"/admin/realms/{_options.Realm}/clients/{internalClientId}",
                representation,
                cancellationToken);
            updateResponse.EnsureSuccessStatusCode();
        }

        return new RotateTenantClientSecretResultModel(request.TenantId, clientId, resolvedSecret);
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

        using var document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
        return document.RootElement.GetProperty("access_token").GetString()
            ?? throw new InvalidOperationException("Unable to acquire Keycloak admin access token.");
    }

    private async Task<string?> FindClientInternalIdAsync(string clientId, CancellationToken cancellationToken)
    {
        using var response = await _httpClient.GetAsync($"/admin/realms/{_options.Realm}/clients?clientId={Uri.EscapeDataString(clientId)}", cancellationToken);
        response.EnsureSuccessStatusCode();
        using var document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);

        foreach (var element in document.RootElement.EnumerateArray())
        {
            if (string.Equals(element.GetProperty("clientId").GetString(), clientId, StringComparison.Ordinal))
            {
                return element.GetProperty("id").GetString();
            }
        }

        return null;
    }

    private async Task<string?> FindUserIdAsync(string username, CancellationToken cancellationToken)
    {
        using var response = await _httpClient.GetAsync($"/admin/realms/{_options.Realm}/users?username={Uri.EscapeDataString(username)}&exact=true", cancellationToken);
        response.EnsureSuccessStatusCode();
        using var document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);

        foreach (var element in document.RootElement.EnumerateArray())
        {
            if (string.Equals(element.GetProperty("username").GetString(), username, StringComparison.OrdinalIgnoreCase))
            {
                return element.GetProperty("id").GetString();
            }
        }

        return null;
    }

    private async Task<string?> EnsureTenantClientAsync(string clientId, string tenantId, string clientSecret, CancellationToken cancellationToken)
    {
        var existingClientId = await FindClientInternalIdAsync(clientId, cancellationToken);
        if (!string.IsNullOrWhiteSpace(existingClientId))
        {
            return existingClientId;
        }

        var payload = new
        {
            clientId,
            enabled = true,
            protocol = "openid-connect",
            publicClient = false,
            secret = clientSecret,
            serviceAccountsEnabled = true,
            standardFlowEnabled = false,
            directAccessGrantsEnabled = true,
            fullScopeAllowed = false,
            defaultClientScopes = new[] { "profile", "email", "roles" },
            attributes = new Dictionary<string, string>
            {
                ["tenant_code"] = tenantId
            },
            protocolMappers = new object[]
            {
                new
                {
                    name = "tenant-id-hardcoded",
                    protocol = "openid-connect",
                    protocolMapper = "oidc-hardcoded-claim-mapper",
                    consentRequired = false,
                    config = new Dictionary<string, string>
                    {
                        ["claim.value"] = tenantId,
                        ["claim.name"] = "tenant_id",
                        ["jsonType.label"] = "String",
                        ["access.token.claim"] = "true",
                        ["id.token.claim"] = "true",
                        ["userinfo.token.claim"] = "true"
                    }
                },
                new
                {
                    name = "scope-default",
                    protocol = "openid-connect",
                    protocolMapper = "oidc-hardcoded-claim-mapper",
                    consentRequired = false,
                    config = new Dictionary<string, string>
                    {
                        ["claim.value"] = "hub.resources.write hub.resources.grant hub.resources.delete",
                        ["claim.name"] = "scope",
                        ["jsonType.label"] = "String",
                        ["access.token.claim"] = "true",
                        ["id.token.claim"] = "false",
                        ["userinfo.token.claim"] = "false"
                    }
                }
            }
        };

        using var response = await _httpClient.PostAsJsonAsync($"/admin/realms/{_options.Realm}/clients", payload, cancellationToken);
        response.EnsureSuccessStatusCode();

        return await FindClientInternalIdAsync(clientId, cancellationToken);
    }

    private async Task<Dictionary<string, JsonElement>> GetClientRepresentationAsync(string internalClientId, CancellationToken cancellationToken)
    {
        using var response = await _httpClient.GetAsync($"/admin/realms/{_options.Realm}/clients/{internalClientId}", cancellationToken);
        response.EnsureSuccessStatusCode();

        using var document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
        return document.RootElement
            .EnumerateObject()
            .ToDictionary(property => property.Name, property => property.Value.Clone(), StringComparer.Ordinal);
    }

    private static string BuildTenantClientId(string tenantId)
    {
        var normalized = new string(tenantId.Trim().ToLowerInvariant().Where(character => char.IsLetterOrDigit(character) || character == '-' || character == '_').ToArray());
        if (string.IsNullOrWhiteSpace(normalized))
        {
            throw new ArgumentException("Tenant identifier contains no valid characters.", nameof(tenantId));
        }

        return $"hub-tenant-{normalized}";
    }

    private static string GenerateOpaqueSecret() => Convert.ToHexString(Guid.NewGuid().ToByteArray()) + Convert.ToHexString(Guid.NewGuid().ToByteArray());

    private void EnsureFeatureEnabled()
    {
        if (!_options.Enabled)
        {
            throw new InvalidOperationException("Keycloak administration is disabled.");
        }
    }

    private static void ValidateTenantId(string tenantId) => ValidateRequired(tenantId, nameof(tenantId));

    private static void ValidateRequired(string? value, string parameterName)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException($"{parameterName} is required.", parameterName);
        }
    }
}
