namespace HubData.Application.Abstractions;

public sealed record CreateTenantRequestModel(string TenantId, string TenantSecret);

public sealed record CreateTenantResultModel(string TenantId, string ClientId, string ClientSecret);

public sealed record CreateUserRequestModel(
    string Username,
    string Password,
    string? Email,
    string? FirstName,
    string? LastName);

public sealed record CreateUserResultModel(string UserId, string Username);

public sealed record AssignUserToTenantRequestModel(string TenantId, string TenantSecret, string? UserId, string? Username);

public sealed record AssignUserToTenantResultModel(string UserId, string Username, string TenantId, string ClientId);

public sealed record AccessTokenRequestModel(
    string? TenantId,
    string GrantType,
    string? Username,
    string? Password,
    string? TenantSecret);

public sealed record AccessTokenResultModel(
    string AccessToken,
    string TokenType,
    int ExpiresIn,
    string? RefreshToken,
    int? RefreshExpiresIn,
    string? Scope);

public sealed record RotateTenantClientSecretRequestModel(string TenantId, string CurrentSecret, string NewSecret);

public sealed record RotateTenantClientSecretResultModel(string TenantId, string ClientId, string ClientSecret);
