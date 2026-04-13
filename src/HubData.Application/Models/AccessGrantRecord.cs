namespace HubData.Application.Models;

public sealed record AccessGrantRecord(
    string GrantId,
    string TenantId,
    string ResourceId,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset ExpiresAtUtc,
    string RequestedBy,
    string? Consumer,
    bool Consumed,
    DateTimeOffset? ConsumedAtUtc);
