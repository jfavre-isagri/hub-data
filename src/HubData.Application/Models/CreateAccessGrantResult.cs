namespace HubData.Application.Models;

public sealed record CreateAccessGrantResult(string ResourceId, string GrantId, string DownloadUrl, DateTimeOffset ExpiresAtUtc);
