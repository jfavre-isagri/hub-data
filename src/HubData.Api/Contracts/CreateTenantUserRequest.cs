namespace HubData.Api.Contracts;

public sealed record CreateTenantUserRequest(
    string TenantId,
    string Username,
    string Password,
    string? Email,
    string? FirstName,
    string? LastName,
    string? ClientSecret);
