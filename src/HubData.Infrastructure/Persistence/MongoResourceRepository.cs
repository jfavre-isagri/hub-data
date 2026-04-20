using HubData.Application.Abstractions;
using HubData.Application.Models;
using HubData.Infrastructure.Options;
using Microsoft.Extensions.Options;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Driver;

namespace HubData.Infrastructure.Persistence;

public sealed class MongoResourceRepository : ResourceRepositoryBase
{
    private readonly IMongoCollection<MongoResourceDocument> _resources;
    private readonly IMongoCollection<MongoAccessGrantDocument> _accessGrants;

    public MongoResourceRepository(IMongoDatabase database, IOptions<MongoOptions> options)
    {
        var mongoOptions = options.Value;
        _resources = database.GetCollection<MongoResourceDocument>(mongoOptions.ResourcesCollectionName);
        _accessGrants = database.GetCollection<MongoAccessGrantDocument>(mongoOptions.AccessGrantsCollectionName);
        EnsureIndexes();
    }

    public override async Task AddResourceAsync(ResourceRecord resource, CancellationToken cancellationToken)
    {
        var document = MongoResourceDocument.From(resource);
        await _resources.InsertOneAsync(document, cancellationToken: cancellationToken);
    }

    public override async Task<ResourceRecord?> GetResourceAsync(string tenantId, string resourceId, CancellationToken cancellationToken)
    {
        var filter = Builders<MongoResourceDocument>.Filter.Where(x => x.TenantId == tenantId && x.ResourceId == resourceId);
        var document = await _resources.Find(filter).FirstOrDefaultAsync(cancellationToken);
        return document?.ToRecord();
    }

    public override async Task DeleteResourceAsync(string tenantId, string resourceId, CancellationToken cancellationToken)
    {
        var filter = Builders<MongoResourceDocument>.Filter.Where(x => x.TenantId == tenantId && x.ResourceId == resourceId);
        await _resources.DeleteOneAsync(filter, cancellationToken);
    }

    public override async Task AddAccessGrantAsync(AccessGrantRecord grant, CancellationToken cancellationToken)
    {
        await _accessGrants.InsertOneAsync(MongoAccessGrantDocument.From(grant), cancellationToken: cancellationToken);
    }

    public override async Task<AccessGrantRecord?> ConsumeAccessGrantAsync(string grantId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var filter = Builders<MongoAccessGrantDocument>.Filter.Where(x => x.GrantId == grantId && !x.Consumed && x.ExpiresAtUtc > now);
        var update = Builders<MongoAccessGrantDocument>.Update
            .Set(x => x.Consumed, true)
            .Set(x => x.ConsumedAtUtc, now);

        var options = new FindOneAndUpdateOptions<MongoAccessGrantDocument>
        {
            ReturnDocument = ReturnDocument.After
        };

        var document = await _accessGrants.FindOneAndUpdateAsync(filter, update, options, cancellationToken);
        return document?.ToRecord();
    }

    public override async Task RevokeOutstandingAccessGrantsAsync(string tenantId, string resourceId, CancellationToken cancellationToken)
    {
        var filter = Builders<MongoAccessGrantDocument>.Filter.Where(x => x.TenantId == tenantId && x.ResourceId == resourceId && !x.Consumed);
        var update = Builders<MongoAccessGrantDocument>.Update.Set(x => x.ExpiresAtUtc, DateTimeOffset.UtcNow);
        await _accessGrants.UpdateManyAsync(filter, update, cancellationToken: cancellationToken);
    }

    public override async Task<IEnumerable<ResourceRecord>> ListResourcesAsync(string tenantId, CancellationToken cancellationToken)
    {
        var filter = Builders<MongoResourceDocument>.Filter.Where(x => x.TenantId == tenantId);
        var documents = await _resources.Find(filter).ToListAsync(cancellationToken);
        return documents.Select(d => d.ToRecord());
    }

    public override async Task<IEnumerable<AccessGrantRecord>> ListAccessGrantsAsync(string tenantId, string resourceId, CancellationToken cancellationToken)
    {
        var filter = Builders<MongoAccessGrantDocument>.Filter.Where(x => x.TenantId == tenantId && x.ResourceId == resourceId);
        var documents = await _accessGrants.Find(filter).ToListAsync(cancellationToken);
        return documents.Select(d => d.ToRecord());
    }

    private void EnsureIndexes()
    {
        var resourceIndexes = new[]
        {
            new CreateIndexModel<MongoResourceDocument>(Builders<MongoResourceDocument>.IndexKeys.Ascending(x => x.ResourceId), new CreateIndexOptions { Unique = true }),
            new CreateIndexModel<MongoResourceDocument>(Builders<MongoResourceDocument>.IndexKeys.Ascending(x => x.TenantId).Ascending(x => x.CreatedAtUtc)),
            new CreateIndexModel<MongoResourceDocument>(Builders<MongoResourceDocument>.IndexKeys.Ascending(x => x.TenantId).Ascending(x => x.HumanName))
        };

        var grantIndexes = new[]
        {
            new CreateIndexModel<MongoAccessGrantDocument>(Builders<MongoAccessGrantDocument>.IndexKeys.Ascending(x => x.GrantId), new CreateIndexOptions { Unique = true }),
            new CreateIndexModel<MongoAccessGrantDocument>(Builders<MongoAccessGrantDocument>.IndexKeys.Ascending(x => x.TenantId).Ascending(x => x.ResourceId).Ascending(x => x.ExpiresAtUtc))
        };

        _resources.Indexes.CreateMany(resourceIndexes);
        _accessGrants.Indexes.CreateMany(grantIndexes);
    }

    private sealed class MongoResourceDocument
    {
        [BsonId]
        public string ResourceId { get; init; } = string.Empty;
        public string TenantId { get; init; } = string.Empty;
        public string HumanName { get; init; } = string.Empty;
        public string OriginalFileName { get; init; } = string.Empty;
        public string Extension { get; init; } = string.Empty;
        public string MimeType { get; init; } = string.Empty;
        public long DecompressedSize { get; init; }
        public string Signature { get; init; } = string.Empty;
        public string SignatureAlgorithm { get; init; } = string.Empty;
        public string CompressionAlgorithm { get; init; } = string.Empty;
        public string StorageObjectKey { get; init; } = string.Empty;
        public DateTimeOffset CreatedAtUtc { get; init; }
        public Dictionary<string, string> OptionalMetadata { get; init; } = new();

        public ResourceRecord ToRecord() => new(
            ResourceId,
            TenantId,
            HumanName,
            OriginalFileName,
            Extension,
            MimeType,
            DecompressedSize,
            Signature,
            SignatureAlgorithm,
            CompressionAlgorithm,
            StorageObjectKey,
            CreatedAtUtc,
            OptionalMetadata);

        public static MongoResourceDocument From(ResourceRecord resource) => new()
        {
            ResourceId = resource.ResourceId,
            TenantId = resource.TenantId,
            HumanName = resource.HumanName,
            OriginalFileName = resource.OriginalFileName,
            Extension = resource.Extension,
            MimeType = resource.MimeType,
            DecompressedSize = resource.DecompressedSize,
            Signature = resource.Signature,
            SignatureAlgorithm = resource.SignatureAlgorithm,
            CompressionAlgorithm = resource.CompressionAlgorithm,
            StorageObjectKey = resource.StorageObjectKey,
            CreatedAtUtc = resource.CreatedAtUtc,
            OptionalMetadata = new Dictionary<string, string>(resource.OptionalMetadata)
        };
    }

    private sealed class MongoAccessGrantDocument
    {
        [BsonId]
        public string GrantId { get; init; } = string.Empty;
        public string TenantId { get; init; } = string.Empty;
        public string ResourceId { get; init; } = string.Empty;
        public DateTimeOffset CreatedAtUtc { get; init; }
        public DateTimeOffset ExpiresAtUtc { get; set; }
        public string RequestedBy { get; init; } = string.Empty;
        public string? Consumer { get; init; }
        public bool Consumed { get; set; }
        public DateTimeOffset? ConsumedAtUtc { get; set; }

        public AccessGrantRecord ToRecord() => new(GrantId, TenantId, ResourceId, CreatedAtUtc, ExpiresAtUtc, RequestedBy, Consumer, Consumed, ConsumedAtUtc);

        public static MongoAccessGrantDocument From(AccessGrantRecord grant) => new()
        {
            GrantId = grant.GrantId,
            TenantId = grant.TenantId,
            ResourceId = grant.ResourceId,
            CreatedAtUtc = grant.CreatedAtUtc,
            ExpiresAtUtc = grant.ExpiresAtUtc,
            RequestedBy = grant.RequestedBy,
            Consumer = grant.Consumer,
            Consumed = grant.Consumed,
            ConsumedAtUtc = grant.ConsumedAtUtc
        };
    }
}
