using System.Net.Http.Json;
using HubData.Api.Contracts;
using HubData.Application.Models;
using HubData.Application.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace HubData.Api.Tests;

public sealed class CogiMigrationFlowTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;
    private const string TestTenantId = "cogi-tenant-123";
    private const string TestSubject = "cogi-user@example.com";

    public CogiMigrationFlowTests(WebApplicationFactory<Program> factory)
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

                services.AddScoped<IResourceService, InMemoryResourceService>();
            });
            
            Environment.SetEnvironmentVariable("Keycloak__Admin__Enabled", "false");
            Environment.SetEnvironmentVariable("Vault__Enabled", "false");
            Environment.SetEnvironmentVariable("HUBDATA_ACCESS_GRANT_KEY", "integration-test-key");
        });
    }

    private HttpClient CreateAuthenticatedClient(string? tenantId = null)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add(TestAuthHandler.TenantHeaderName, tenantId ?? TestTenantId);
        client.DefaultRequestHeaders.Add(TestAuthHandler.SubjectHeaderName, TestSubject);
        return client;
    }

    [Fact]
    public async Task CogiMigrationFlow_UploadResourceAndConfirm()
    {
        using var client = CreateAuthenticatedClient(TestTenantId);
        
        var testContent = "Sample migration data for COGI";
        var testFileName = "cogi_export.json";
        var uploadResult = await UploadResourceAsync(client, "COGI Migration Package", testFileName, testContent);
        var resourceId = uploadResult.ResourceId;
        
        Assert.NotNull(resourceId);
        Assert.NotEmpty(resourceId);
        
        // Act: Step 2 - List all resources for the tenant to confirm upload
        var listResponse = await client.GetAsync("/api/v1/resources");
        listResponse.EnsureSuccessStatusCode();
        
        var listResult = await listResponse.Content.ReadFromJsonAsync<ListResourcesResponse>();
        Assert.NotNull(listResult);
        
        // Assert: Verify the uploaded resource appears in the list
        var uploadedResource = listResult.Resources.FirstOrDefault(r => r.ResourceId == resourceId);
        Assert.NotNull(uploadedResource);
        Assert.Equal("COGI Migration Package", uploadedResource.Name);
        Assert.Equal(testFileName, uploadedResource.OriginalFileName);
        Assert.Equal(testContent.Length, uploadedResource.DecompressedSize);
    }

    [Fact]
    public async Task CogiMigrationFlow_UploadResourceAndCreateAccessGrants()
    {
        using var client = CreateAuthenticatedClient(TestTenantId);
        
        var testContent = "COGI migration data with access grants";
        var testFileName = "cogi_data_with_grants.json";
        var uploadResult = await UploadResourceAsync(client, "COGI Data Package with Grants", testFileName, testContent);
        var resourceId = uploadResult.ResourceId;
        
        // Act: Step 2 - Create an access grant for the resource (Bobbee accessing the data)
        var grantRequest = new CreateAccessGrantRequest
        {
            Consumer = "bobbee-system",
            TtlMinutes = 60
        };
        
        var grantResponse = await client.PostAsJsonAsync($"/api/v1/resources/{resourceId}/accesses", grantRequest);
        grantResponse.EnsureSuccessStatusCode();
        
        var grantResult = await grantResponse.Content.ReadFromJsonAsync<CreateAccessGrantResponse>();
        Assert.NotNull(grantResult);
        
        // Act: Step 3 - List all access grants for the resource
        var listGrantsResponse = await client.GetAsync($"/api/v1/resources/{resourceId}/accesses");
        listGrantsResponse.EnsureSuccessStatusCode();
        
        var listGrantsResult = await listGrantsResponse.Content.ReadFromJsonAsync<ListAccessGrantsResponse>();
        Assert.NotNull(listGrantsResult);
        
        // Assert: Verify the grant was created and appears in the list
        Assert.NotEmpty(listGrantsResult.AccessGrants);
        var createdGrant = listGrantsResult.AccessGrants.FirstOrDefault(g => g.GrantId == grantResult.GrantId);
        Assert.NotNull(createdGrant);
        Assert.Equal("bobbee-system", createdGrant.Consumer);
        Assert.False(createdGrant.Consumed);
    }

    [Fact]
    public async Task CogiMigrationFlow_FullFlowWithMultipleResources()
    {
        using var client = CreateAuthenticatedClient(TestTenantId);
        
        // Arrange: Create multiple test files
        var resources = new[]
        {
            ("User Profile Data", "user_profile.json", "User profile information"),
            ("Documents Archive", "documents.tar.gz", "Compressed documents"),
            ("Metadata", "metadata.json", "System metadata")
        };
        
        var uploadedResourceIds = new List<string>();
        
        // Act: Upload multiple resources
        foreach (var (name, fileName, fileContent) in resources)
        {
            var uploadResultData = await UploadResourceAsync(client, name, fileName, fileContent);
            uploadedResourceIds.Add(uploadResultData.ResourceId);
        }
        
        // Act: List all resources
        var listResponse = await client.GetAsync("/api/v1/resources");
        listResponse.EnsureSuccessStatusCode();
        
        var listResult = await listResponse.Content.ReadFromJsonAsync<ListResourcesResponse>();
        Assert.NotNull(listResult);
        
        // Assert: Verify all resources were uploaded and listed
        Assert.NotEmpty(listResult.Resources);
        foreach (var resourceId in uploadedResourceIds)
        {
            var foundResource = listResult.Resources.FirstOrDefault(r => r.ResourceId == resourceId);
            Assert.NotNull(foundResource);
        }
        
        // Act: For each resource, create access grants and list them
        foreach (var resourceId in uploadedResourceIds)
        {
            var grantRequest = new CreateAccessGrantRequest
            {
                Consumer = "bobbee-consumer",
                TtlMinutes = 120
            };
            var grantResponse = await client.PostAsJsonAsync($"/api/v1/resources/{resourceId}/accesses", grantRequest);
            grantResponse.EnsureSuccessStatusCode();
            
            var grantsListResponse = await client.GetAsync($"/api/v1/resources/{resourceId}/accesses");
            grantsListResponse.EnsureSuccessStatusCode();
            
            var grantsListResult = await grantsListResponse.Content.ReadFromJsonAsync<ListAccessGrantsResponse>();
            Assert.NotNull(grantsListResult);
            Assert.NotEmpty(grantsListResult.AccessGrants);
        }
    }

    private static async Task<StoreResourceResponse> UploadResourceAsync(HttpClient client, string name, string fileName, string payload)
    {
        var request = new StoreResourceRequest
        {
            Name = name,
            FileName = fileName,
            ContentType = "application/json",
            Metadata = new Dictionary<string, string> { ["payload"] = payload }
        };

        var uploadResponse = await client.PostAsJsonAsync("/api/v1/resources", request);
        uploadResponse.EnsureSuccessStatusCode();

        var uploadResult = await uploadResponse.Content.ReadFromJsonAsync<StoreResourceResponse>();
        Assert.NotNull(uploadResult);
        Assert.False(string.IsNullOrWhiteSpace(uploadResult.UploadUrl));
        return uploadResult;
    }
}

file sealed class InMemoryResourceService : IResourceService
{
    private static readonly Dictionary<string, List<ResourceRecord>> ResourcesByTenant = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, List<AccessGrantRecord>> GrantsByResource = new(StringComparer.Ordinal);

    public Task<StoredResourceResult> StoreAsync(StoreResourceCommand command, CancellationToken cancellationToken)
    {
        var resourceId = Guid.NewGuid().ToString("N");
        var createdAt = DateTimeOffset.UtcNow;
        var key = $"{command.TenantId}/{resourceId}";
        var payload = command.OptionalMetadata.Values.TryGetValue("payload", out var value) ? value : string.Empty;
        var decompressedSize = payload.Length;

        var record = new ResourceRecord(
            resourceId,
            command.TenantId,
            command.Name,
            command.FileName,
            Path.GetExtension(command.FileName),
            command.ContentType,
            decompressedSize,
            "test-signature",
            "SHA-256",
            "none",
            key,
            createdAt,
            new Dictionary<string, string>(command.OptionalMetadata.Values));

        lock (ResourcesByTenant)
        {
            if (!ResourcesByTenant.TryGetValue(command.TenantId, out var resources))
            {
                resources = [];
                ResourcesByTenant[command.TenantId] = resources;
            }

            resources.Add(record);
        }

        var uploadUrl = $"https://object-storage.local/{key}?signature=fake";
        return Task.FromResult(new StoredResourceResult(resourceId, createdAt, uploadUrl));
    }

    public Task<CreateAccessGrantResult> CreateAccessGrantAsync(CreateAccessGrantCommand command, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var ttl = command.TimeToLive ?? TimeSpan.FromMinutes(15);
        var grantId = Guid.NewGuid().ToString("N");

        var grant = new AccessGrantRecord(
            grantId,
            command.TenantId,
            command.ResourceId,
            now,
            now.Add(ttl),
            command.RequestedBy,
            command.Consumer,
            false,
            null);

        lock (GrantsByResource)
        {
            if (!GrantsByResource.TryGetValue(command.ResourceId, out var grants))
            {
                grants = [];
                GrantsByResource[command.ResourceId] = grants;
            }

            grants.Add(grant);
        }

        var downloadUrl = $"http://localhost/api/v1/resources/{command.ResourceId}/download?grant=test-{grantId}";
        return Task.FromResult(new CreateAccessGrantResult(command.ResourceId, grantId, downloadUrl, grant.ExpiresAtUtc));
    }

    public Task<DownloadResourceResult> DownloadAsync(string accessGrantToken, CancellationToken cancellationToken)
    {
        throw new NotSupportedException("Download is not used in these tests.");
    }

    public Task DeleteAsync(string tenantId, string resourceId, CancellationToken cancellationToken)
    {
        lock (ResourcesByTenant)
        {
            if (!ResourcesByTenant.TryGetValue(tenantId, out var resources))
            {
                return Task.CompletedTask;
            }

            resources.RemoveAll(resource => string.Equals(resource.ResourceId, resourceId, StringComparison.Ordinal));
        }

        return Task.CompletedTask;
    }

    public Task<IEnumerable<ResourceRecord>> ListResourcesAsync(string tenantId, CancellationToken cancellationToken)
    {
        lock (ResourcesByTenant)
        {
            var resources = ResourcesByTenant.TryGetValue(tenantId, out var list)
                ? list.ToArray()
                : Array.Empty<ResourceRecord>();

            return Task.FromResult<IEnumerable<ResourceRecord>>(resources);
        }
    }

    public Task<IEnumerable<AccessGrantRecord>> ListAccessGrantsAsync(string tenantId, string resourceId, CancellationToken cancellationToken)
    {
        lock (GrantsByResource)
        {
            var grants = GrantsByResource.TryGetValue(resourceId, out var list)
                ? list.Where(grant => string.Equals(grant.TenantId, tenantId, StringComparison.Ordinal)).ToArray()
                : Array.Empty<AccessGrantRecord>();

            return Task.FromResult<IEnumerable<AccessGrantRecord>>(grants);
        }
    }
}
