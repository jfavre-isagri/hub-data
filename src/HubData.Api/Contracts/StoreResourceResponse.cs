namespace HubData.Api.Contracts;

public sealed record StoreResourceResponse(string ResourceId, DateTimeOffset CreatedAtUtc, string UploadUrl);
