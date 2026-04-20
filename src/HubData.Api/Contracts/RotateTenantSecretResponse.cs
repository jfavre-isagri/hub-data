namespace HubData.Api.Contracts;

public sealed record RotateTenantSecretResponse(string TenantId, string ClientId, string ClientSecret);
