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

        var signupRequest = new CreateTenantUserRequest(
            TenantA,
            "alice.migration",
            "P@ssw0rd!",
            "alice@example.com",
            "Alice",
            "Migration",
            "cogi-secret");

        var signupResponse = await cogiClient.PostAsJsonAsync("/api/v1/identity/users", signupRequest);
        signupResponse.EnsureSuccessStatusCode();

        var createdUser = await signupResponse.Content.ReadFromJsonAsync<CreateTenantUserResponse>();
        Assert.NotNull(createdUser);
        Assert.Equal(TenantA, createdUser.TenantId);
        Assert.NotEmpty(createdUser.UserId);

        var signinRequest = new IssueAccessTokenRequest(
            TenantA,
            "password",
            "alice.migration",
            "P@ssw0rd!",
            null);

        var signinResponse = await cogiClient.PostAsJsonAsync("/api/v1/identity/token", signinRequest);
        signinResponse.EnsureSuccessStatusCode();

        var token = await signinResponse.Content.ReadFromJsonAsync<IssueAccessTokenResponse>();
        Assert.NotNull(token);
        Assert.NotEmpty(token.AccessToken);
        Assert.Equal("Bearer", token.TokenType);

        const string payload = "{\"resources\":[{\"id\":\"r-1\"}],\"user\":\"alice.migration\"}";
        using var uploadRequest = new MultipartFormDataContent();
        uploadRequest.Add(new StringContent("COGI user migration package"), "humanName");
        uploadRequest.Add(new StringContent("{\"origin\":\"cogi\",\"target\":\"bobbee\"}"), "optionalMetadataJson");
        uploadRequest.Add(new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(payload))), "file", "migration.json");

        var uploadResponse = await cogiClient.PostAsync("/api/v1/resources", uploadRequest);
        uploadResponse.EnsureSuccessStatusCode();

        var stored = await uploadResponse.Content.ReadFromJsonAsync<StoreResourceResponse>();
        Assert.NotNull(stored);

        var resourcesResponse = await cogiClient.GetAsync("/api/v1/resources");
        resourcesResponse.EnsureSuccessStatusCode();

        var resources = await resourcesResponse.Content.ReadFromJsonAsync<ListResourcesResponse>();
        Assert.NotNull(resources);
        var uploadedResource = resources.Resources.Single(r => r.ResourceId == stored.ResourceId);
        Assert.Equal("COGI user migration package", uploadedResource.HumanName);
        Assert.Equal("migration.json", uploadedResource.OriginalFileName);
        Assert.Equal(payload.Length, uploadedResource.DecompressedSize);

        var grantRequest = new CreateAccessGrantRequest
        {
            Consumer = "bobbee-import-worker",
            TtlMinutes = 30
        };

        var grantResponse = await cogiClient.PostAsJsonAsync($"/api/v1/resources/{stored.ResourceId}/access-grants", grantRequest);
        grantResponse.EnsureSuccessStatusCode();

        var grant = await grantResponse.Content.ReadFromJsonAsync<CreateAccessGrantResponse>();
        Assert.NotNull(grant);
        Assert.Equal(stored.ResourceId, grant.ResourceId);

        var grantsResponse = await cogiClient.GetAsync($"/api/v1/resources/{stored.ResourceId}/access-grants");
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

    private static async Task<string> UploadResourceAsync(HttpClient client, string humanName, string fileName, string payload)
    {
        using var uploadRequest = new MultipartFormDataContent();
        uploadRequest.Add(new StringContent(humanName), "humanName");
        uploadRequest.Add(new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(payload))), "file", fileName);

        var response = await client.PostAsync("/api/v1/resources", uploadRequest);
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

    public async Task<StoredResourceResult> StoreAsync(StoreResourceCommand command, CancellationToken cancellationToken)
    {
        await using var buffer = new MemoryStream();
        await command.Content.CopyToAsync(buffer, cancellationToken);

        var resourceId = Guid.NewGuid().ToString("N");
        var createdAt = DateTimeOffset.UtcNow;
        var bytes = buffer.ToArray();
        var contentType = string.IsNullOrWhiteSpace(command.ContentType) ? "application/octet-stream" : command.ContentType;

        var snapshot = new ResourceSnapshot(
            resourceId,
            command.TenantId,
            command.HumanName,
            command.FileName,
            contentType,
            createdAt,
            bytes,
            new Dictionary<string, string>(command.OptionalMetadata.Values));

        lock (_gate)
        {
            _resources[resourceId] = snapshot;
        }

        return new StoredResourceResult(resourceId, createdAt);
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
                    resource.HumanName,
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
        string HumanName,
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
    private readonly Dictionary<string, TenantUserSnapshot> _usersByTenantAndUsername = new(StringComparer.OrdinalIgnoreCase);

    public override Task EnsureServiceAccountAsync(ServiceAccountBootstrapRequest request, CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    public override Task<CreateTenantUserResultModel> CreateTenantUserAsync(CreateTenantUserRequestModel request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.TenantId) || string.IsNullOrWhiteSpace(request.Username) || string.IsNullOrWhiteSpace(request.Password))
        {
            throw new ArgumentException("TenantId, Username and Password are required.");
        }

        var key = BuildUserKey(request.TenantId, request.Username);
        lock (_gate)
        {
            if (_usersByTenantAndUsername.ContainsKey(key))
            {
                throw new InvalidOperationException("The user already exists.");
            }

            var snapshot = new TenantUserSnapshot(
                Guid.NewGuid().ToString("N"),
                request.TenantId,
                request.Username,
                request.Password,
                $"client-{request.TenantId}");

            _usersByTenantAndUsername[key] = snapshot;

            return Task.FromResult(new CreateTenantUserResultModel(snapshot.UserId, snapshot.TenantId, snapshot.ClientId));
        }
    }

    public override Task<AccessTokenResultModel> IssueAccessTokenAsync(AccessTokenRequestModel request, CancellationToken cancellationToken)
    {
        if (!string.Equals(request.GrantType, "password", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(request.GrantType, "client_credentials", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Unsupported grant type.");
        }

        if (string.Equals(request.GrantType, "password", StringComparison.OrdinalIgnoreCase))
        {
            var key = BuildUserKey(request.TenantId, request.Username ?? string.Empty);

            lock (_gate)
            {
                if (!_usersByTenantAndUsername.TryGetValue(key, out var user) || !string.Equals(user.Password, request.Password, StringComparison.Ordinal))
                {
                    throw new UnauthorizedAccessException("Invalid username/password.");
                }
            }
        }

        var token = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{request.TenantId}:{request.GrantType}:{request.Username ?? "service-account"}"));
        return Task.FromResult(new AccessTokenResultModel(token, "Bearer", 3600, null, null, "hub.resources.read hub.resources.write hub.resources.grant"));
    }

    public override Task<RotateTenantClientSecretResultModel> RotateTenantClientSecretAsync(RotateTenantClientSecretRequestModel request, CancellationToken cancellationToken)
    {
        var secret = string.IsNullOrWhiteSpace(request.NewSecret) ? Guid.NewGuid().ToString("N") : request.NewSecret;
        return Task.FromResult(new RotateTenantClientSecretResultModel(request.TenantId, $"client-{request.TenantId}", secret));
    }

    private static string BuildUserKey(string tenantId, string username)
    {
        return $"{tenantId}:{username}";
    }

    private sealed record TenantUserSnapshot(
        string UserId,
        string TenantId,
        string Username,
        string Password,
        string ClientId);
}
