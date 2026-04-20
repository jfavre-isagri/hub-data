using HubData.Application.Abstractions;
using HubData.Application.Models;
using HubData.Application.Options;
using HubData.Application.Services;
using Microsoft.Extensions.Options;

namespace HubData.Application.Tests;

public sealed class ResourceServiceTests
{
    [Fact]
    public async Task StoreAsync_RejectsMetadataLargerThan500Bytes()
    {
        var service = CreateService();
        var largeValue = new string('a', 600);
        await using var stream = new MemoryStream([1, 2, 3]);

        await Assert.ThrowsAsync<ArgumentException>(() => service.StoreAsync(
            new StoreResourceCommand(
                "tenant-a",
                "Migration dossier",
                "migration.zip",
                "application/zip",
                new OptionalMetadata(new Dictionary<string, string> { ["note"] = largeValue }),
                stream,
                "tester"),
            CancellationToken.None));
    }

    [Fact]
    public async Task CreateAccessGrantAsync_ReturnsSignedDownloadUrl()
    {
        var repository = new FakeRepository();
        repository.Resources["tenant-a/resource-1"] = new ResourceRecord(
            "resource-1",
            "tenant-a",
            "Dossier client",
            "dossier.zip",
            ".zip",
            "application/zip",
            3,
            "abc",
            "SHA-256",
            "gzip",
            "tenant-a/resource-1.zip.gz",
            DateTimeOffset.UtcNow,
            new Dictionary<string, string>());

        var service = CreateService(repository: repository);
        var result = await service.CreateAccessGrantAsync(new CreateAccessGrantCommand("resource-1", "tenant-a", "tester", "bobbee", TimeSpan.FromMinutes(15)), CancellationToken.None);

        Assert.Equal("resource-1", result.ResourceId);
        Assert.Contains("/api/v1/resources/resource-1/download?grant=", result.DownloadUrl, StringComparison.Ordinal);
    }

    private static ResourceService CreateService(FakeRepository? repository = null)
    {
        return new ResourceService(
            repository ?? new FakeRepository(),
            new FakeStorageClient(),
            new FakeCompressionService(),
            new FakeContentInspector(),
            new FakeAccessGrantTokenService(),
            new FakeClock(),
                Microsoft.Extensions.Options.Options.Create(new HubDataSecurityOptions { PublicBaseUrl = "http://localhost:8080" }));
    }

    private sealed class FakeRepository : ResourceRepositoryBase
    {
        public Dictionary<string, ResourceRecord> Resources { get; } = new();
        public Dictionary<string, AccessGrantRecord> Grants { get; } = new();

        public override Task AddResourceAsync(ResourceRecord resource, CancellationToken cancellationToken)
        {
            Resources[$"{resource.TenantId}/{resource.ResourceId}"] = resource;
            return Task.CompletedTask;
        }

        public override Task<ResourceRecord?> GetResourceAsync(string tenantId, string resourceId, CancellationToken cancellationToken)
        {
            Resources.TryGetValue($"{tenantId}/{resourceId}", out var resource);
            return Task.FromResult(resource);
        }

        public override Task<IEnumerable<ResourceRecord>> ListResourcesAsync(string tenantId, CancellationToken cancellationToken)
        {
            var resources = Resources.Values.Where(resource => string.Equals(resource.TenantId, tenantId, StringComparison.Ordinal));
            return Task.FromResult<IEnumerable<ResourceRecord>>(resources);
        }

        public override Task DeleteResourceAsync(string tenantId, string resourceId, CancellationToken cancellationToken)
        {
            Resources.Remove($"{tenantId}/{resourceId}");
            return Task.CompletedTask;
        }

        public override Task AddAccessGrantAsync(AccessGrantRecord grant, CancellationToken cancellationToken)
        {
            Grants[grant.GrantId] = grant;
            return Task.CompletedTask;
        }

        public override Task<AccessGrantRecord?> ConsumeAccessGrantAsync(string grantId, DateTimeOffset now, CancellationToken cancellationToken)
        {
            Grants.TryGetValue(grantId, out var grant);
            return Task.FromResult(grant);
        }

        public override Task<IEnumerable<AccessGrantRecord>> ListAccessGrantsAsync(string tenantId, string resourceId, CancellationToken cancellationToken)
        {
            var grants = Grants.Values.Where(grant =>
                string.Equals(grant.TenantId, tenantId, StringComparison.Ordinal)
                && string.Equals(grant.ResourceId, resourceId, StringComparison.Ordinal));

            return Task.FromResult<IEnumerable<AccessGrantRecord>>(grants);
        }

        public override Task RevokeOutstandingAccessGrantsAsync(string tenantId, string resourceId, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class FakeStorageClient : ObjectStorageClientBase
    {
        public override Task UploadAsync(string objectKey, Stream content, string contentType, IDictionary<string, string> metadata, CancellationToken cancellationToken) => Task.CompletedTask;
        public override Task<Stream> OpenReadAsync(string objectKey, CancellationToken cancellationToken) => Task.FromResult<Stream>(new MemoryStream([1, 2, 3]));
        public override Task DeleteAsync(string objectKey, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class FakeCompressionService : CompressionServiceBase
    {
        public override string AlgorithmName => "gzip";
        public override Task CompressAsync(Stream source, Stream destination, CancellationToken cancellationToken) => source.CopyToAsync(destination, cancellationToken);
        public override Stream OpenDecompressionStream(Stream source) => source;
    }

    private sealed class FakeContentInspector : ContentInspectorBase
    {
        public override Task<ContentInspectionResult> InspectAsync(Stream content, CancellationToken cancellationToken) => Task.FromResult(new ContentInspectionResult(3, "abc", "SHA-256"));
    }

    private sealed class FakeAccessGrantTokenService : AccessGrantTokenServiceBase
    {
        public override Task<string> CreateTokenAsync(AccessGrantRecord grant, CancellationToken cancellationToken) => Task.FromResult($"grant-{grant.GrantId}");
        public override Task<AccessGrantTokenPayload> ValidateTokenAsync(string token, CancellationToken cancellationToken) => Task.FromResult(new AccessGrantTokenPayload("grant-1", "tenant-a", "resource-1", DateTimeOffset.UtcNow.AddMinutes(5)));
    }

    private sealed class FakeClock : SystemClockBase
    {
        public override DateTimeOffset UtcNow => new(2026, 4, 13, 12, 0, 0, TimeSpan.Zero);
    }
}
