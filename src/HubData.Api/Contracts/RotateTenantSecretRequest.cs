namespace HubData.Api.Contracts;

public sealed record RotateTenantSecretRequest(string CurrentSecret, string NewSecret);
