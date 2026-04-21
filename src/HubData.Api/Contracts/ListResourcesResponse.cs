namespace HubData.Api.Contracts;

public sealed record ListResourcesResponse(IEnumerable<ResourceSummary> Resources);

public sealed record ResourceSummary(
    string ResourceId,
    string Name,
    string OriginalFileName,
    long DecompressedSize,
    DateTimeOffset CreatedAtUtc);
