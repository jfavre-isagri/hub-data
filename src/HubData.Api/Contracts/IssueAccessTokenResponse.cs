namespace HubData.Api.Contracts;

public sealed record IssueAccessTokenResponse(
    string AccessToken,
    string TokenType,
    int ExpiresIn,
    string? RefreshToken,
    int? RefreshExpiresIn,
    string? Scope);
