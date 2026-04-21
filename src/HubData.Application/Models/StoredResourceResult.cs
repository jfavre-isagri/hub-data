namespace HubData.Application.Models;

public sealed record StoredResourceResult(string ResourceId, DateTimeOffset CreatedAtUtc, string UploadUrl);
