namespace HubData.Application.Models;

public sealed record ResourceRecord(
    string ResourceId,
    string TenantId,
    string Name,
    string OriginalFileName,
    string Extension,
    string MimeType,
    long DecompressedSize,
    string Signature,
    string SignatureAlgorithm,
    string CompressionAlgorithm,
    string StorageObjectKey,
    DateTimeOffset CreatedAtUtc,
    IReadOnlyDictionary<string, string> OptionalMetadata);
