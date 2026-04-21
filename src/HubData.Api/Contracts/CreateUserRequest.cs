namespace HubData.Api.Contracts;

public sealed record CreateUserRequest(
    string Username,
    string Password,
    string? Email,
    string? FirstName,
    string? LastName);