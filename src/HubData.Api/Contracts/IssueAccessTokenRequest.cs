namespace HubData.Api.Contracts;

public sealed record IssueAccessTokenRequest(
    string? TenantId,
    string GrantType,
    string? Username,
    string? Password,
    string? TenantSecret);
