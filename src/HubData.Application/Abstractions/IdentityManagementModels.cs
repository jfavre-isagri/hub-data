namespace HubData.Application.Abstractions;

public sealed record CreateTenantUserRequestModel(
    string TenantId,
    string Username,
    string Password,
    string? Email,
    string? FirstName,
    string? LastName,
    string? ClientSecret);

public sealed record CreateTenantUserResultModel(string UserId, string TenantId, string ClientId);

public sealed record AccessTokenRequestModel(
    string TenantId,
    string GrantType,
    string? Username,
    string? Password,
    string? ClientSecret);

public sealed record AccessTokenResultModel(
    string AccessToken,
    string TokenType,
    int ExpiresIn,
    string? RefreshToken,
    int? RefreshExpiresIn,
    string? Scope);

public sealed record RotateTenantClientSecretRequestModel(string TenantId, string? NewSecret);

public sealed record RotateTenantClientSecretResultModel(string TenantId, string ClientId, string ClientSecret);
