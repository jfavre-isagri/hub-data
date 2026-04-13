namespace HubData.Api.Contracts;

public sealed record CreateAccessGrantResponse(string ResourceId, string GrantId, string DownloadUrl, DateTimeOffset ExpiresAtUtc);
