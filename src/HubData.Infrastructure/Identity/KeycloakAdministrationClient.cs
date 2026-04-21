using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HubData.Application.Abstractions;
using HubData.Infrastructure.Options;
using Microsoft.Extensions.Options;

namespace HubData.Infrastructure.Identity;

public sealed class KeycloakAdministrationClient : IdentityAdministrationClientBase
{
    private const string GlobalUserClientId = "hub-data-global-user";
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

    public override async Task<CreateTenantResultModel> CreateTenantAsync(CreateTenantRequestModel request, CancellationToken cancellationToken)
    {
        ValidateTenantId(request.TenantId);
        ValidateRequired(request.TenantSecret, nameof(request.TenantSecret));

        EnsureFeatureEnabled();

        var clientId = BuildTenantClientId(request.TenantId);

        var accessToken = await GetAdminTokenAsync(cancellationToken);
        _httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        var existingClientId = await FindClientInternalIdAsync(clientId, cancellationToken);
        if (!string.IsNullOrWhiteSpace(existingClientId))
        {
            throw new InvalidOperationException($"Tenant '{request.TenantId}' already exists.");
        }

        var internalClientId = await EnsureTenantClientAsync(clientId, request.TenantId, request.TenantSecret, cancellationToken);
        if (string.IsNullOrWhiteSpace(internalClientId))
        {
            throw new InvalidOperationException($"Unable to resolve tenant client '{clientId}'.");
        }

        return new CreateTenantResultModel(request.TenantId, clientId, request.TenantSecret);
    }

    public override async Task DeleteTenantAsync(string tenantId, CancellationToken cancellationToken)
    {
        ValidateTenantId(tenantId);
        EnsureFeatureEnabled();

        var clientId = BuildTenantClientId(tenantId);
        var accessToken = await GetAdminTokenAsync(cancellationToken);
        _httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        var internalClientId = await FindClientInternalIdAsync(clientId, cancellationToken);
        if (string.IsNullOrWhiteSpace(internalClientId))
        {
            return;
        }

        using var deleteResponse = await _httpClient.DeleteAsync($"/admin/realms/{_options.Realm}/clients/{internalClientId}", cancellationToken);
        deleteResponse.EnsureSuccessStatusCode();
    }

    public override async Task<CreateUserResultModel> CreateUserAsync(CreateUserRequestModel request, CancellationToken cancellationToken)
    {
        ValidateRequired(request.Username, nameof(request.Username));
        ValidateRequired(request.Password, nameof(request.Password));

        EnsureFeatureEnabled();

        var accessToken = await GetAdminTokenAsync(cancellationToken);
        _httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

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

        await EnsureGlobalUserClientAsync(cancellationToken);

        return new CreateUserResultModel(userId, request.Username);
    }

    public override async Task<AssignUserToTenantResultModel> AssignUserToTenantAsync(AssignUserToTenantRequestModel request, CancellationToken cancellationToken)
    {
        ValidateTenantId(request.TenantId);
        ValidateRequired(request.TenantSecret, nameof(request.TenantSecret));
        if (string.IsNullOrWhiteSpace(request.UserId) && string.IsNullOrWhiteSpace(request.Username))
        {
            throw new ArgumentException("Either UserId or Username is required.", nameof(request));
        }

        EnsureFeatureEnabled();

        var clientId = BuildTenantClientId(request.TenantId);
        var accessToken = await GetAdminTokenAsync(cancellationToken);
        _httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        var internalClientId = await FindClientInternalIdAsync(clientId, cancellationToken);
        if (string.IsNullOrWhiteSpace(internalClientId))
        {
            throw new InvalidOperationException($"Tenant '{request.TenantId}' was not found.");
        }

        await ValidateClientSecretAsync(internalClientId, request.TenantSecret, cancellationToken);

        var userRepresentation = await ResolveUserRepresentationAsync(request.UserId, request.Username, cancellationToken);
        var userId = userRepresentation["id"].GetString()
            ?? throw new InvalidOperationException("Unable to resolve user identifier.");
        var username = userRepresentation["username"].GetString()
            ?? throw new InvalidOperationException("Unable to resolve username.");

        var tenantIds = ExtractUserAttributeValues(userRepresentation, "tenant_ids");
        if (tenantIds.Contains(request.TenantId, StringComparer.Ordinal))
        {
            throw new InvalidOperationException($"User '{username}' is already attached to tenant '{request.TenantId}'.");
        }

        if (IsServiceAccount(userRepresentation) && tenantIds.Count > 0)
        {
            throw new InvalidOperationException($"Service account '{username}' can only be attached to a single tenant.");
        }

        tenantIds.Add(request.TenantId);
        userRepresentation["attributes"] = BuildUserAttributesElement(userRepresentation, tenantIds);

        using var updateResponse = await _httpClient.PutAsJsonAsync(
            $"/admin/realms/{_options.Realm}/users/{userId}",
            userRepresentation,
            cancellationToken);
        updateResponse.EnsureSuccessStatusCode();

        return new AssignUserToTenantResultModel(userId, username, request.TenantId, clientId);
    }

    public override async Task<AccessTokenResultModel> IssueAccessTokenAsync(AccessTokenRequestModel request, CancellationToken cancellationToken)
    {
        ValidateRequired(request.GrantType, nameof(request.GrantType));

        EnsureFeatureEnabled();

        var grantType = request.GrantType.Trim().ToLowerInvariant();
        if (grantType is not "password" and not "client_credentials")
        {
            throw new ArgumentException("Grant type must be either 'password' or 'client_credentials'.", nameof(request));
        }

        string clientId;
        var form = new Dictionary<string, string>
        {
            ["grant_type"] = grantType
        };

        if (string.IsNullOrWhiteSpace(request.TenantId))
        {
            if (grantType != "password")
            {
                throw new ArgumentException("Global access tokens only support the 'password' grant type.", nameof(request));
            }

            ValidateRequired(request.Username, nameof(request.Username));
            ValidateRequired(request.Password, nameof(request.Password));

            await EnsureGlobalUserClientAsync(cancellationToken);
            clientId = GlobalUserClientId;
        }
        else
        {
            ValidateTenantId(request.TenantId);
            clientId = BuildTenantClientId(request.TenantId);

            var accessToken = await GetAdminTokenAsync(cancellationToken);
            _httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            var internalClientId = await FindClientInternalIdAsync(clientId, cancellationToken);
            if (string.IsNullOrWhiteSpace(internalClientId))
            {
                throw new InvalidOperationException($"Tenant '{request.TenantId}' was not found.");
            }

            if (grantType == "client_credentials")
            {
                ValidateRequired(request.TenantSecret, nameof(request.TenantSecret));
                await ValidateClientSecretAsync(internalClientId, request.TenantSecret!, cancellationToken);
                form["client_secret"] = request.TenantSecret!;
            }
            else
            {
                ValidateRequired(request.Username, nameof(request.Username));
                ValidateRequired(request.Password, nameof(request.Password));
                await EnsureUserAttachedToTenantAsync(request.Username!, request.TenantId!, cancellationToken);
            }
        }

        form["client_id"] = clientId;

        if (grantType == "password")
        {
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
        ValidateRequired(request.CurrentSecret, nameof(request.CurrentSecret));
        ValidateRequired(request.NewSecret, nameof(request.NewSecret));
        EnsureFeatureEnabled();

        var clientId = BuildTenantClientId(request.TenantId);
        var accessToken = await GetAdminTokenAsync(cancellationToken);
        _httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        var internalClientId = await FindClientInternalIdAsync(clientId, cancellationToken);
        if (string.IsNullOrWhiteSpace(internalClientId))
        {
            throw new InvalidOperationException($"Tenant client '{clientId}' was not found.");
        }

        await ValidateClientSecretAsync(internalClientId, request.CurrentSecret, cancellationToken);

        var representation = await GetClientRepresentationAsync(internalClientId, cancellationToken);
        representation["secret"] = JsonSerializer.SerializeToElement(request.NewSecret);

        using var updateResponse = await _httpClient.PutAsJsonAsync(
            $"/admin/realms/{_options.Realm}/clients/{internalClientId}",
            representation,
            cancellationToken);
        updateResponse.EnsureSuccessStatusCode();

        return new RotateTenantClientSecretResultModel(request.TenantId, clientId, request.NewSecret);
    }

    private async Task EnsureGlobalUserClientAsync(CancellationToken cancellationToken)
    {
        var accessToken = await GetAdminTokenAsync(cancellationToken);
        _httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        var existingClientId = await FindClientInternalIdAsync(GlobalUserClientId, cancellationToken);
        if (!string.IsNullOrWhiteSpace(existingClientId))
        {
            return;
        }

        var payload = new
        {
            clientId = GlobalUserClientId,
            enabled = true,
            protocol = "openid-connect",
            publicClient = true,
            serviceAccountsEnabled = false,
            standardFlowEnabled = false,
            directAccessGrantsEnabled = true,
            defaultClientScopes = new[] { "profile", "email", "roles" }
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

    private async Task<Dictionary<string, JsonElement>> ResolveUserRepresentationAsync(string? userId, string? username, CancellationToken cancellationToken)
    {
        var resolvedUserId = userId;
        if (string.IsNullOrWhiteSpace(resolvedUserId))
        {
            resolvedUserId = await FindUserIdAsync(username!, cancellationToken);
        }

        if (string.IsNullOrWhiteSpace(resolvedUserId))
        {
            throw new InvalidOperationException("The requested user was not found.");
        }

        using var response = await _httpClient.GetAsync($"/admin/realms/{_options.Realm}/users/{resolvedUserId}", cancellationToken);
        response.EnsureSuccessStatusCode();

        using var document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
        return document.RootElement
            .EnumerateObject()
            .ToDictionary(property => property.Name, property => property.Value.Clone(), StringComparer.Ordinal);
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
                    name = "audience-hub-data-api",
                    protocol = "openid-connect",
                    protocolMapper = "oidc-audience-mapper",
                    consentRequired = false,
                    config = new Dictionary<string, string>
                    {
                        ["included.client.audience"] = "hub-data-api",
                        ["id.token.claim"] = "false",
                        ["access.token.claim"] = "true"
                    }
                },
                new
                {
                    name = "roles-default",
                    protocol = "openid-connect",
                    protocolMapper = "oidc-hardcoded-claim-mapper",
                    consentRequired = false,
                    config = new Dictionary<string, string>
                    {
                        ["claim.value"] = "hub-writer hub-grant hub-admin",
                        ["claim.name"] = "roles",
                        ["jsonType.label"] = "String",
                        ["access.token.claim"] = "true",
                        ["id.token.claim"] = "false",
                        ["userinfo.token.claim"] = "false"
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

    private async Task ValidateClientSecretAsync(string internalClientId, string expectedSecret, CancellationToken cancellationToken)
    {
        using var response = await _httpClient.GetAsync($"/admin/realms/{_options.Realm}/clients/{internalClientId}/client-secret", cancellationToken);
        response.EnsureSuccessStatusCode();

        using var document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
        var currentSecret = document.RootElement.GetProperty("value").GetString();
        if (!string.Equals(currentSecret, expectedSecret, StringComparison.Ordinal))
        {
            throw new UnauthorizedAccessException("The provided tenant secret is invalid.");
        }
    }

    private async Task EnsureUserAttachedToTenantAsync(string username, string tenantId, CancellationToken cancellationToken)
    {
        var representation = await ResolveUserRepresentationAsync(userId: null, username, cancellationToken);
        var tenantIds = ExtractUserAttributeValues(representation, "tenant_ids");
        if (!tenantIds.Contains(tenantId, StringComparer.Ordinal))
        {
            throw new UnauthorizedAccessException($"User '{username}' is not attached to tenant '{tenantId}'.");
        }
    }

    private static List<string> ExtractUserAttributeValues(Dictionary<string, JsonElement> userRepresentation, string attributeName)
    {
        if (!userRepresentation.TryGetValue("attributes", out var attributesElement) || attributesElement.ValueKind != JsonValueKind.Object)
        {
            return [];
        }

        if (!attributesElement.TryGetProperty(attributeName, out var tenantIdsElement) || tenantIdsElement.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return tenantIdsElement
            .EnumerateArray()
            .Select(element => element.GetString())
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Cast<string>()
            .ToList();
    }

    private static JsonElement BuildUserAttributesElement(Dictionary<string, JsonElement> userRepresentation, IReadOnlyCollection<string> tenantIds)
    {
        var attributes = new Dictionary<string, object?>(StringComparer.Ordinal);

        if (userRepresentation.TryGetValue("attributes", out var existingAttributes) && existingAttributes.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in existingAttributes.EnumerateObject())
            {
                attributes[property.Name] = ConvertAttributeValue(property.Value);
            }
        }

        attributes["tenant_ids"] = tenantIds.ToArray();
        return JsonSerializer.SerializeToElement(attributes);
    }

    private static object? ConvertAttributeValue(JsonElement element)
    {
        return element.ValueKind switch
        {
            JsonValueKind.Array => element.EnumerateArray().Select(item => item.GetString()).ToArray(),
            JsonValueKind.String => element.GetString(),
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.Null => null,
            _ => element.GetRawText()
        };
    }

    private static bool IsServiceAccount(Dictionary<string, JsonElement> userRepresentation)
    {
        if (userRepresentation.TryGetValue("serviceAccountClientId", out var serviceAccountClientIdElement)
            && serviceAccountClientIdElement.ValueKind == JsonValueKind.String
            && !string.IsNullOrWhiteSpace(serviceAccountClientIdElement.GetString()))
        {
            return true;
        }

        if (!userRepresentation.TryGetValue("username", out var usernameElement) || usernameElement.ValueKind != JsonValueKind.String)
        {
            return false;
        }

        var username = usernameElement.GetString();
        return !string.IsNullOrWhiteSpace(username)
            && username.StartsWith("service-account-", StringComparison.OrdinalIgnoreCase);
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
