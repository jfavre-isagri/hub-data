namespace HubData.Api.Contracts;

public sealed record AttachUserToTenantResponse(string UserId, string Username, string TenantId, string ClientId);