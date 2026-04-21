using System.Net.Http.Json;
using System.Text;
using HubData.Api.Contracts;
using HubData.Application.Abstractions;
using HubData.Application.Models;
using HubData.Application.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace HubData.Api.Tests;

public sealed class CogiMigrationAcceptanceFlowTests : IClassFixture<WebApplicationFactory<Program>>
{
    private const string TenantA = "cogi-tenant-a";
    private const string TenantB = "cogi-tenant-b";

    private readonly WebApplicationFactory<Program> _factory;

    public CogiMigrationAcceptanceFlowTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureTestServices(services =>
            {
                services
                    .AddAuthentication(options =>
                    {
                        options.DefaultAuthenticateScheme = TestAuthHandler.SchemeName;
                        options.DefaultChallengeScheme = TestAuthHandler.SchemeName;
                    })
                    .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.SchemeName, _ => { });

                services.AddSingleton<IIdentityAdministrationClient, InMemoryIdentityAdministrationClient>();
                services.AddSingleton<IResourceService, InMemoryAcceptanceResourceService>();
            });

            Environment.SetEnvironmentVariable("Keycloak__Admin__Enabled", "false");
            Environment.SetEnvironmentVariable("Vault__Enabled", "false");
            Environment.SetEnvironmentVariable("HUBDATA_ACCESS_GRANT_KEY", "acceptance-test-key");
        });
    }

    private HttpClient CreateAuthenticatedClient(string tenantId, string subject)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add(TestAuthHandler.TenantHeaderName, tenantId);
        client.DefaultRequestHeaders.Add(TestAuthHandler.SubjectHeaderName, subject);
        return client;
    }

    [Fact]
    public async Task CogiToBobbee_MainAcceptanceFlow_CompletesEndToEnd()
    {
        using var cogiClient = CreateAuthenticatedClient(TenantA, "cogi-migration-bot");
        using var bobbeeClient = _factory.CreateClient();

        var createTenantResponse = await cogiClient.PostAsJsonAsync(
            "/api/v1/tenants",
            new CreateTenantRequest(TenantA, "cogi-secret"));
        createTenantResponse.EnsureSuccessStatusCode();

        var createdTenant = await createTenantResponse.Content.ReadFromJsonAsync<CreateTenantResponse>();
        Assert.NotNull(createdTenant);
        Assert.Equal(TenantA, createdTenant.TenantId);

        var createUserResponse = await cogiClient.PostAsJsonAsync(
            "/api/v1/users",
            new CreateUserRequest(
                "alice.migration",
                "P@ssw0rd!",
                "alice@example.com",
                "Alice",
                "Migration"));
        createUserResponse.EnsureSuccessStatusCode();

        var createdUser = await createUserResponse.Content.ReadFromJsonAsync<CreateUserResponse>();
        Assert.NotNull(createdUser);
        Assert.NotEmpty(createdUser.UserId);

        var attachResponse = await cogiClient.PostAsJsonAsync(
            $"/api/v1/tenants/{TenantA}/users",
            new AttachUserToTenantRequest("cogi-secret", createdUser.UserId, null));
        attachResponse.EnsureSuccessStatusCode();

        var attachedUser = await attachResponse.Content.ReadFromJsonAsync<AttachUserToTenantResponse>();
        Assert.NotNull(attachedUser);
        Assert.Equal(TenantA, attachedUser.TenantId);

        var globalSigninRequest = new IssueAccessTokenRequest(
            null,
            "password",
            "alice.migration",
            "P@ssw0rd!",
            null);

        var globalSigninResponse = await cogiClient.PostAsJsonAsync("/api/v1/token", globalSigninRequest);
        globalSigninResponse.EnsureSuccessStatusCode();

        var globalToken = await globalSigninResponse.Content.ReadFromJsonAsync<IssueAccessTokenResponse>();
        Assert.NotNull(globalToken);
        Assert.NotEmpty(globalToken.AccessToken);

        var tenantSigninRequest = new IssueAccessTokenRequest(
            TenantA,
            "password",
            "alice.migration",
            "P@ssw0rd!",
            null);

        var signinResponse = await cogiClient.PostAsJsonAsync("/api/v1/token", tenantSigninRequest);
        signinResponse.EnsureSuccessStatusCode();

        var token = await signinResponse.Content.ReadFromJsonAsync<IssueAccessTokenResponse>();
        Assert.NotNull(token);
        Assert.NotEmpty(token.AccessToken);
        Assert.Equal("Bearer", token.TokenType);
        Assert.NotEqual(globalToken.AccessToken, token.AccessToken);

        const string payload = "{\"resources\":[{\"id\":\"r-1\"}],\"user\":\"alice.migration\"}";
        var uploadResponse = await cogiClient.PostAsJsonAsync(
            "/api/v1/resources",
            new StoreResourceRequest
            {
                Name = "COGI user migration package",
                FileName = "migration.json",
                ContentType = "application/json",
                Metadata = new Dictionary<string, string>
                {
                    ["origin"] = "cogi",
                    ["target"] = "bobbee",
                    ["payload"] = payload
                }
            });
        uploadResponse.EnsureSuccessStatusCode();

        var stored = await uploadResponse.Content.ReadFromJsonAsync<StoreResourceResponse>();
        Assert.NotNull(stored);

        var resourcesResponse = await cogiClient.GetAsync("/api/v1/resources");
        resourcesResponse.EnsureSuccessStatusCode();

        var resources = await resourcesResponse.Content.ReadFromJsonAsync<ListResourcesResponse>();
        Assert.NotNull(resources);
        var uploadedResource = resources.Resources.Single(r => r.ResourceId == stored.ResourceId);
        Assert.Equal("COGI user migration package", uploadedResource.Name);
        Assert.Equal("migration.json", uploadedResource.OriginalFileName);
        Assert.Equal(payload.Length, uploadedResource.DecompressedSize);

        var grantRequest = new CreateAccessGrantRequest
        {
            Consumer = "bobbee-import-worker",
            TtlMinutes = 30
        };

        var grantResponse = await cogiClient.PostAsJsonAsync($"/api/v1/resources/{stored.ResourceId}/accesses", grantRequest);
        grantResponse.EnsureSuccessStatusCode();

        var grant = await grantResponse.Content.ReadFromJsonAsync<CreateAccessGrantResponse>();
        Assert.NotNull(grant);
        Assert.Equal(stored.ResourceId, grant.ResourceId);

        var grantsResponse = await cogiClient.GetAsync($"/api/v1/resources/{stored.ResourceId}/accesses");
        grantsResponse.EnsureSuccessStatusCode();

        var grants = await grantsResponse.Content.ReadFromJsonAsync<ListAccessGrantsResponse>();
        Assert.NotNull(grants);
        Assert.Contains(grants.AccessGrants, g => g.GrantId == grant.GrantId && g.Consumer == "bobbee-import-worker");

        var downloadUri = new Uri(grant.DownloadUrl, UriKind.Absolute);
        var downloadResponse = await bobbeeClient.GetAsync(downloadUri.PathAndQuery);
        downloadResponse.EnsureSuccessStatusCode();

        var downloadedContent = await downloadResponse.Content.ReadAsStringAsync();
        Assert.Equal(payload, downloadedContent);

        var deleteResponse = await cogiClient.DeleteAsync($"/api/v1/resources/{stored.ResourceId}");
        Assert.Equal(System.Net.HttpStatusCode.NoContent, deleteResponse.StatusCode);

        var afterDeleteResponse = await cogiClient.GetAsync("/api/v1/resources");
        afterDeleteResponse.EnsureSuccessStatusCode();

        var afterDeleteResources = await afterDeleteResponse.Content.ReadFromJsonAsync<ListResourcesResponse>();
        Assert.NotNull(afterDeleteResources);
        Assert.DoesNotContain(afterDeleteResources.Resources, resource => resource.ResourceId == stored.ResourceId);
    }

    [Fact]
    public async Task CogiToBobbee_AcceptanceFlow_IsolatesTenants()
    {
        using var tenantAClient = CreateAuthenticatedClient(TenantA, "tenant-a-bot");
        using var tenantBClient = CreateAuthenticatedClient(TenantB, "tenant-b-bot");

        var tenantAResourceId = await UploadResourceAsync(tenantAClient, "Tenant A package", "a.json", "{\"tenant\":\"A\"}");
        var tenantBResourceId = await UploadResourceAsync(tenantBClient, "Tenant B package", "b.json", "{\"tenant\":\"B\"}");

        var tenantAResourcesResponse = await tenantAClient.GetAsync("/api/v1/resources");
        tenantAResourcesResponse.EnsureSuccessStatusCode();
        var tenantAResources = await tenantAResourcesResponse.Content.ReadFromJsonAsync<ListResourcesResponse>();

        var tenantBResourcesResponse = await tenantBClient.GetAsync("/api/v1/resources");
        tenantBResourcesResponse.EnsureSuccessStatusCode();
        var tenantBResources = await tenantBResourcesResponse.Content.ReadFromJsonAsync<ListResourcesResponse>();

        Assert.NotNull(tenantAResources);
        Assert.NotNull(tenantBResources);

        Assert.Contains(tenantAResources.Resources, resource => resource.ResourceId == tenantAResourceId);
        Assert.DoesNotContain(tenantAResources.Resources, resource => resource.ResourceId == tenantBResourceId);

        Assert.Contains(tenantBResources.Resources, resource => resource.ResourceId == tenantBResourceId);
        Assert.DoesNotContain(tenantBResources.Resources, resource => resource.ResourceId == tenantAResourceId);
    }

    private static async Task<string> UploadResourceAsync(HttpClient client, string name, string fileName, string payload)
    {
        var response = await client.PostAsJsonAsync(
            "/api/v1/resources",
            new StoreResourceRequest
            {
                Name = name,
                FileName = fileName,
                ContentType = "application/json",
                Metadata = new Dictionary<string, string> { ["payload"] = payload }
            });
        response.EnsureSuccessStatusCode();

        var body = await response.Content.ReadFromJsonAsync<StoreResourceResponse>();
        Assert.NotNull(body);
        return body.ResourceId;
    }
}

internal sealed class InMemoryAcceptanceResourceService : IResourceService
{
    private readonly object _gate = new();
    private readonly Dictionary<string, ResourceSnapshot> _resources = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<AccessGrantSnapshot>> _grantsByResource = new(StringComparer.Ordinal);
    private readonly Dictionary<string, AccessGrantSnapshot> _grantsByToken = new(StringComparer.Ordinal);

    public Task<StoredResourceResult> StoreAsync(StoreResourceCommand command, CancellationToken cancellationToken)
    {
        var resourceId = Guid.NewGuid().ToString("N");
        var createdAt = DateTimeOffset.UtcNow;
        var payload = command.OptionalMetadata.Values.TryGetValue("payload", out var value) ? value : string.Empty;
        var bytes = Encoding.UTF8.GetBytes(payload);
        var contentType = string.IsNullOrWhiteSpace(command.ContentType) ? "application/octet-stream" : command.ContentType;

        var snapshot = new ResourceSnapshot(
            resourceId,
            command.TenantId,
            command.Name,
            command.FileName,
            contentType,
            createdAt,
            bytes,
            new Dictionary<string, string>(command.OptionalMetadata.Values));

        lock (_gate)
        {
            _resources[resourceId] = snapshot;
        }

        var uploadUrl = $"https://object-storage.local/{command.TenantId}/{resourceId}?signature=fake";
        return Task.FromResult(new StoredResourceResult(resourceId, createdAt, uploadUrl));
    }

    public Task<CreateAccessGrantResult> CreateAccessGrantAsync(CreateAccessGrantCommand command, CancellationToken cancellationToken)
    {
        ResourceSnapshot resource;
        lock (_gate)
        {
            if (!_resources.TryGetValue(command.ResourceId, out resource!) || !string.Equals(resource.TenantId, command.TenantId, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("Resource not found for tenant.");
            }
        }

        var now = DateTimeOffset.UtcNow;
        var ttl = command.TimeToLive ?? TimeSpan.FromMinutes(15);
        var grantId = Guid.NewGuid().ToString("N");
        var token = $"grant-{grantId}";

        var grant = new AccessGrantSnapshot(
            command.ResourceId,
            grantId,
            command.TenantId,
            command.Consumer ?? "unknown",
            now,
            now.Add(ttl),
            token,
            Consumed: false,
            ConsumedAtUtc: null,
            RequestedBy: command.RequestedBy);

        lock (_gate)
        {
            if (!_grantsByResource.TryGetValue(command.ResourceId, out var resourceGrants))
            {
                resourceGrants = [];
                _grantsByResource[command.ResourceId] = resourceGrants;
            }

            resourceGrants.Add(grant);
            _grantsByToken[token] = grant;
        }

        var downloadUrl = $"http://localhost/api/v1/resources/{resource.ResourceId}/download?grant={token}";
        return Task.FromResult(new CreateAccessGrantResult(resource.ResourceId, grantId, downloadUrl, grant.ExpiresAtUtc));
    }

    public Task<DownloadResourceResult> DownloadAsync(string accessGrantToken, CancellationToken cancellationToken)
    {
        AccessGrantSnapshot grant;
        ResourceSnapshot resource;

        lock (_gate)
        {
            if (!_grantsByToken.TryGetValue(accessGrantToken, out grant!))
            {
                throw new UnauthorizedAccessException("Unknown access grant.");
            }

            if (grant.ExpiresAtUtc <= DateTimeOffset.UtcNow)
            {
                throw new UnauthorizedAccessException("Expired access grant.");
            }

            if (!_resources.TryGetValue(grant.ResourceId, out resource!))
            {
                throw new InvalidOperationException("Resource not found.");
            }
        }

        var stream = new MemoryStream(resource.Content, writable: false);
        return Task.FromResult(new DownloadResourceResult(resource.ResourceId, stream, resource.OriginalFileName, resource.ContentType, resource.Content.LongLength));
    }

    public Task DeleteAsync(string tenantId, string resourceId, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (_resources.TryGetValue(resourceId, out var resource) && string.Equals(resource.TenantId, tenantId, StringComparison.Ordinal))
            {
                _resources.Remove(resourceId);
                _grantsByResource.Remove(resourceId);
            }
        }

        return Task.CompletedTask;
    }

    public Task<IEnumerable<ResourceRecord>> ListResourcesAsync(string tenantId, CancellationToken cancellationToken)
    {
        List<ResourceRecord> items;
        lock (_gate)
        {
            items = _resources.Values
                .Where(resource => string.Equals(resource.TenantId, tenantId, StringComparison.Ordinal))
                .Select(resource => new ResourceRecord(
                    resource.ResourceId,
                    resource.TenantId,
                    resource.Name,
                    resource.OriginalFileName,
                    Path.GetExtension(resource.OriginalFileName),
                    resource.ContentType,
                    resource.Content.LongLength,
                    "test-signature",
                    "SHA-256",
                    "none",
                    $"{resource.TenantId}/{resource.ResourceId}",
                    resource.CreatedAtUtc,
                    resource.OptionalMetadata))
                .ToList();
        }

        return Task.FromResult<IEnumerable<ResourceRecord>>(items);
    }

    public Task<IEnumerable<AccessGrantRecord>> ListAccessGrantsAsync(string tenantId, string resourceId, CancellationToken cancellationToken)
    {
        List<AccessGrantRecord> items;
        lock (_gate)
        {
            if (!_grantsByResource.TryGetValue(resourceId, out var grants))
            {
                items = [];
            }
            else
            {
                items = grants
                    .Where(grant => string.Equals(grant.TenantId, tenantId, StringComparison.Ordinal))
                    .Select(grant => new AccessGrantRecord(
                        grant.GrantId,
                        grant.TenantId,
                        grant.ResourceId,
                        grant.CreatedAtUtc,
                        grant.ExpiresAtUtc,
                        grant.RequestedBy,
                        grant.Consumer,
                        grant.Consumed,
                        grant.ConsumedAtUtc))
                    .ToList();
            }
        }

        return Task.FromResult<IEnumerable<AccessGrantRecord>>(items);
    }

    private sealed record ResourceSnapshot(
        string ResourceId,
        string TenantId,
        string Name,
        string OriginalFileName,
        string ContentType,
        DateTimeOffset CreatedAtUtc,
        byte[] Content,
        IReadOnlyDictionary<string, string> OptionalMetadata);

    private sealed record AccessGrantSnapshot(
        string ResourceId,
        string GrantId,
        string TenantId,
        string Consumer,
        DateTimeOffset CreatedAtUtc,
        DateTimeOffset ExpiresAtUtc,
        string Token,
        bool Consumed,
        DateTimeOffset? ConsumedAtUtc,
        string RequestedBy);
}

internal sealed class InMemoryIdentityAdministrationClient : IdentityAdministrationClientBase
{
    private readonly object _gate = new();
    private readonly Dictionary<string, TenantSnapshot> _tenantsById = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, UserSnapshot> _usersById = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _userIdsByUsername = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, HashSet<string>> _tenantMembershipsByUserId = new(StringComparer.Ordinal);

    public override Task EnsureServiceAccountAsync(ServiceAccountBootstrapRequest request, CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    public override Task<CreateTenantResultModel> CreateTenantAsync(CreateTenantRequestModel request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.TenantId) || string.IsNullOrWhiteSpace(request.TenantSecret))
        {
            throw new ArgumentException("TenantId and TenantSecret are required.");
        }

        lock (_gate)
        {
            if (_tenantsById.ContainsKey(request.TenantId))
            {
                throw new InvalidOperationException("The tenant already exists.");
            }

            var snapshot = new TenantSnapshot(
                request.TenantId,
                request.TenantSecret,
                $"client-{request.TenantId}");

            _tenantsById[request.TenantId] = snapshot;

            return Task.FromResult(new CreateTenantResultModel(snapshot.TenantId, snapshot.ClientId, snapshot.TenantSecret));
        }
    }

    public override Task DeleteTenantAsync(string tenantId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(tenantId))
        {
            throw new ArgumentException("TenantId is required.");
        }

        lock (_gate)
        {
            _tenantsById.Remove(tenantId);
            foreach (var memberships in _tenantMembershipsByUserId.Values)
            {
                memberships.Remove(tenantId);
            }
        }

        return Task.CompletedTask;
    }

    public override Task<CreateUserResultModel> CreateUserAsync(CreateUserRequestModel request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Username) || string.IsNullOrWhiteSpace(request.Password))
        {
            throw new ArgumentException("Username and Password are required.");
        }

        lock (_gate)
        {
            if (_userIdsByUsername.ContainsKey(request.Username))
            {
                throw new InvalidOperationException("The user already exists.");
            }

            var user = new UserSnapshot(Guid.NewGuid().ToString("N"), request.Username, request.Password);
            _usersById[user.UserId] = user;
            _userIdsByUsername[user.Username] = user.UserId;
            _tenantMembershipsByUserId[user.UserId] = [];

            return Task.FromResult(new CreateUserResultModel(user.UserId, user.Username));
        }
    }

    public override Task<AssignUserToTenantResultModel> AssignUserToTenantAsync(AssignUserToTenantRequestModel request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.TenantId) || string.IsNullOrWhiteSpace(request.TenantSecret))
        {
            throw new ArgumentException("TenantId and TenantSecret are required.");
        }

        lock (_gate)
        {
            if (!_tenantsById.TryGetValue(request.TenantId, out var tenant))
            {
                throw new InvalidOperationException("The tenant does not exist.");
            }

            if (!string.Equals(tenant.TenantSecret, request.TenantSecret, StringComparison.Ordinal))
            {
                throw new UnauthorizedAccessException("Invalid tenant secret.");
            }

            var user = ResolveUserSnapshot(request.UserId, request.Username);
            var memberships = _tenantMembershipsByUserId[user.UserId];
            if (!memberships.Add(request.TenantId))
            {
                throw new InvalidOperationException("The user is already attached to the tenant.");
            }

            return Task.FromResult(new AssignUserToTenantResultModel(user.UserId, user.Username, request.TenantId, tenant.ClientId));
        }
    }

    public override Task<AccessTokenResultModel> IssueAccessTokenAsync(AccessTokenRequestModel request, CancellationToken cancellationToken)
    {
        if (!string.Equals(request.GrantType, "password", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(request.GrantType, "client_credentials", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Unsupported grant type.");
        }

        if (string.IsNullOrWhiteSpace(request.TenantId) && string.Equals(request.GrantType, "client_credentials", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Global tokens only support the password grant.");
        }

        if (string.Equals(request.GrantType, "password", StringComparison.OrdinalIgnoreCase))
        {
            lock (_gate)
            {
                var user = ResolveUserSnapshot(userId: null, request.Username);
                if (!string.Equals(user.Password, request.Password, StringComparison.Ordinal))
                {
                    throw new UnauthorizedAccessException("Invalid username/password.");
                }

                if (!string.IsNullOrWhiteSpace(request.TenantId) && !_tenantMembershipsByUserId[user.UserId].Contains(request.TenantId))
                {
                    throw new UnauthorizedAccessException("User is not attached to the tenant.");
                }
            }
        }
        else
        {
            lock (_gate)
            {
                if (!_tenantsById.TryGetValue(request.TenantId!, out var tenant))
                {
                    throw new InvalidOperationException("The tenant does not exist.");
                }

                if (!string.Equals(tenant.TenantSecret, request.TenantSecret, StringComparison.Ordinal))
                {
                    throw new UnauthorizedAccessException("Invalid tenant secret.");
                }
            }
        }

        var tokenScope = string.IsNullOrWhiteSpace(request.TenantId) ? "global" : request.TenantId;
        var token = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{tokenScope}:{request.GrantType}:{request.Username ?? "service-account"}"));
        return Task.FromResult(new AccessTokenResultModel(token, "Bearer", 3600, null, null, "hub.resources.read hub.resources.write hub.resources.grant"));
    }

    public override Task<RotateTenantClientSecretResultModel> RotateTenantClientSecretAsync(RotateTenantClientSecretRequestModel request, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (!_tenantsById.TryGetValue(request.TenantId, out var tenant))
            {
                throw new InvalidOperationException("The tenant does not exist.");
            }

            if (!string.Equals(tenant.TenantSecret, request.CurrentSecret, StringComparison.Ordinal))
            {
                throw new UnauthorizedAccessException("Invalid tenant secret.");
            }

            var updatedTenant = tenant with { TenantSecret = request.NewSecret };
            _tenantsById[request.TenantId] = updatedTenant;
            return Task.FromResult(new RotateTenantClientSecretResultModel(request.TenantId, updatedTenant.ClientId, updatedTenant.TenantSecret));
        }
    }

    private UserSnapshot ResolveUserSnapshot(string? userId, string? username)
    {
        if (!string.IsNullOrWhiteSpace(userId) && _usersById.TryGetValue(userId, out var byId))
        {
            return byId;
        }

        if (!string.IsNullOrWhiteSpace(username) && _userIdsByUsername.TryGetValue(username, out var resolvedUserId))
        {
            return _usersById[resolvedUserId];
        }

        throw new InvalidOperationException("The user does not exist.");
    }

    private sealed record TenantSnapshot(
        string TenantId,
        string TenantSecret,
        string ClientId);

    private sealed record UserSnapshot(
        string UserId,
        string Username,
        string Password);
}
