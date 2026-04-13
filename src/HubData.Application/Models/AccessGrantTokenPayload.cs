namespace HubData.Application.Models;

public sealed record AccessGrantTokenPayload(string GrantId, string TenantId, string ResourceId, DateTimeOffset ExpiresAtUtc);
