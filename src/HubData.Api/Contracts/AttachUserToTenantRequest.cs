namespace HubData.Api.Contracts;

public sealed record AttachUserToTenantRequest(string TenantSecret, string? UserId, string? Username);