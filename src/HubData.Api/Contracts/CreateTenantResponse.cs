namespace HubData.Api.Contracts;

public sealed record CreateTenantResponse(string TenantId, string ClientId, string ClientSecret);