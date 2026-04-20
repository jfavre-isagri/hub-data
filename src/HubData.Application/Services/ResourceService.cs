using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using HubData.Application.Abstractions;
using HubData.Application.Models;
using HubData.Application.Options;
using Microsoft.Extensions.Options;

namespace HubData.Application.Services;

public sealed class ResourceService : IResourceService
{
    private const int OptionalMetadataLimitBytes = 500;
    private readonly IResourceRepository _repository;
    private readonly IObjectStorageClient _storageClient;
    private readonly ICompressionService _compressionService;
    private readonly IContentInspector _contentInspector;
    private readonly IAccessGrantTokenService _accessGrantTokenService;
    private readonly ISystemClock _clock;
    private readonly HubDataSecurityOptions _securityOptions;

    public ResourceService(
        IResourceRepository repository,
        IObjectStorageClient storageClient,
        ICompressionService compressionService,
        IContentInspector contentInspector,
        IAccessGrantTokenService accessGrantTokenService,
        ISystemClock clock,
        IOptions<HubDataSecurityOptions> securityOptions)
    {
        _repository = repository;
        _storageClient = storageClient;
        _compressionService = compressionService;
        _contentInspector = contentInspector;
        _accessGrantTokenService = accessGrantTokenService;
        _clock = clock;
        _securityOptions = securityOptions.Value;
    }

    public async Task<StoredResourceResult> StoreAsync(StoreResourceCommand command, CancellationToken cancellationToken)
    {
        ValidateCommand(command);

        var now = _clock.UtcNow;
        var resourceId = Guid.NewGuid().ToString("N");
        var extension = Path.GetExtension(command.FileName);
        var objectKey = BuildObjectKey(command.TenantId, resourceId, extension);
        var rawTempPath = Path.GetTempFileName();
        var compressedTempPath = Path.GetTempFileName();

        try
        {
            await using (var tempRaw = File.Create(rawTempPath))
            {
                await command.Content.CopyToAsync(tempRaw, cancellationToken);
            }

            await using var rawInputForSignature = File.OpenRead(rawTempPath);
            var inspection = await _contentInspector.InspectAsync(rawInputForSignature, cancellationToken);

            await using (var rawInputForCompression = File.OpenRead(rawTempPath))
            await using (var compressedOutput = File.Create(compressedTempPath))
            {
                await _compressionService.CompressAsync(rawInputForCompression, compressedOutput, cancellationToken);
            }

            await using var compressedInput = File.OpenRead(compressedTempPath);
            await _storageClient.UploadAsync(
                objectKey,
                compressedInput,
                "application/octet-stream",
                new Dictionary<string, string>
                {
                    ["tenantId"] = command.TenantId,
                    ["resourceId"] = resourceId,
                    ["humanName"] = command.HumanName,
                    ["compression"] = _compressionService.AlgorithmName,
                    ["signatureAlgorithm"] = inspection.SignatureAlgorithm
                },
                cancellationToken);

            var resource = new ResourceRecord(
                resourceId,
                command.TenantId,
                command.HumanName,
                command.FileName,
                extension,
                command.ContentType,
                inspection.DecompressedSize,
                inspection.Signature,
                inspection.SignatureAlgorithm,
                _compressionService.AlgorithmName,
                objectKey,
                now,
                new Dictionary<string, string>(command.OptionalMetadata.Values));

            await _repository.AddResourceAsync(resource, cancellationToken);

            return new StoredResourceResult(resourceId, now);
        }
        finally
        {
            SafeDelete(rawTempPath);
            SafeDelete(compressedTempPath);
        }
    }

    public async Task<CreateAccessGrantResult> CreateAccessGrantAsync(CreateAccessGrantCommand command, CancellationToken cancellationToken)
    {
        var resource = await _repository.GetResourceAsync(command.TenantId, command.ResourceId, cancellationToken);
        if (resource is null)
        {
            throw new InvalidOperationException("The requested resource was not found.");
        }

        var now = _clock.UtcNow;
        var ttl = command.TimeToLive ?? TimeSpan.FromMinutes(_securityOptions.DefaultAccessGrantTtlMinutes);
        var grant = new AccessGrantRecord(
            Guid.NewGuid().ToString("N"),
            command.TenantId,
            command.ResourceId,
            now,
            now.Add(ttl),
            command.RequestedBy,
            command.Consumer,
            false,
            null);

        await _repository.AddAccessGrantAsync(grant, cancellationToken);
        var token = await _accessGrantTokenService.CreateTokenAsync(grant, cancellationToken);
        var downloadUrl = $"{_securityOptions.PublicBaseUrl.TrimEnd('/')}/api/v1/resources/{command.ResourceId}/download?grant={Uri.EscapeDataString(token)}";

        return new CreateAccessGrantResult(command.ResourceId, grant.GrantId, downloadUrl, grant.ExpiresAtUtc);
    }

    public async Task<DownloadResourceResult> DownloadAsync(string accessGrantToken, CancellationToken cancellationToken)
    {
        var tokenPayload = await _accessGrantTokenService.ValidateTokenAsync(accessGrantToken, cancellationToken);
        var grant = await _repository.ConsumeAccessGrantAsync(tokenPayload.GrantId, _clock.UtcNow, cancellationToken);
        if (grant is null)
        {
            throw new InvalidOperationException("The access grant is invalid, expired, or already used.");
        }

        var resource = await _repository.GetResourceAsync(grant.TenantId, grant.ResourceId, cancellationToken);
        if (resource is null)
        {
            throw new InvalidOperationException("The requested resource was not found.");
        }

        var compressed = await _storageClient.OpenReadAsync(resource.StorageObjectKey, cancellationToken);
        var decompressed = _compressionService.OpenDecompressionStream(compressed);
        return new DownloadResourceResult(resource.ResourceId, decompressed, resource.OriginalFileName, resource.MimeType, resource.DecompressedSize);
    }

    public async Task DeleteAsync(string tenantId, string resourceId, CancellationToken cancellationToken)
    {
        var resource = await _repository.GetResourceAsync(tenantId, resourceId, cancellationToken);
        if (resource is null)
        {
            return;
        }

        await _storageClient.DeleteAsync(resource.StorageObjectKey, cancellationToken);
        await _repository.RevokeOutstandingAccessGrantsAsync(tenantId, resourceId, cancellationToken);
        await _repository.DeleteResourceAsync(tenantId, resourceId, cancellationToken);
    }

    public async Task<IEnumerable<ResourceRecord>> ListResourcesAsync(string tenantId, CancellationToken cancellationToken)
    {
        return await _repository.ListResourcesAsync(tenantId, cancellationToken);
    }

    public async Task<IEnumerable<AccessGrantRecord>> ListAccessGrantsAsync(string tenantId, string resourceId, CancellationToken cancellationToken)
    {
        return await _repository.ListAccessGrantsAsync(tenantId, resourceId, cancellationToken);
    }

    private static void ValidateCommand(StoreResourceCommand command)
    {
        if (string.IsNullOrWhiteSpace(command.TenantId))
        {
            throw new ArgumentException("Tenant identifier is required.", nameof(command));
        }

        if (string.IsNullOrWhiteSpace(command.HumanName))
        {
            throw new ArgumentException("Human-readable name is required.", nameof(command));
        }

        if (string.IsNullOrWhiteSpace(command.FileName))
        {
            throw new ArgumentException("Original file name is required.", nameof(command));
        }

        if (string.IsNullOrWhiteSpace(command.ContentType))
        {
            throw new ArgumentException("Content type is required.", nameof(command));
        }

        var metadataJson = JsonSerializer.Serialize(command.OptionalMetadata.Values);
        if (Encoding.UTF8.GetByteCount(metadataJson) > OptionalMetadataLimitBytes)
        {
            throw new ArgumentException("Optional metadata must not exceed 500 bytes.", nameof(command));
        }
    }

    private static string BuildObjectKey(string tenantId, string resourceId, string extension)
    {
        var safeExtension = string.IsNullOrWhiteSpace(extension) ? ".bin" : extension;
        return $"{tenantId}/{resourceId}{safeExtension}.gz";
    }

    private static void SafeDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
