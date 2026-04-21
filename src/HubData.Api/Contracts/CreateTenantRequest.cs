namespace HubData.Api.Contracts;

public sealed record CreateTenantRequest(string TenantId, string TenantSecret);