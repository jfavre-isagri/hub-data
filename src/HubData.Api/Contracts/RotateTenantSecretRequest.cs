namespace HubData.Api.Contracts;

public sealed record RotateTenantSecretRequest(string TenantId, string? NewSecret);
