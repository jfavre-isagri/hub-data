namespace HubData.Api.Contracts;

public sealed record CreateTenantUserResponse(string UserId, string TenantId, string ClientId);
