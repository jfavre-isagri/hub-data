using HubData.Api.Contracts;
using HubData.Application.Abstractions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HubData.Api.Controllers;

[ApiController]
[Route("api/v1/identity")]
public sealed class IdentityController : ControllerBase
{
    private readonly IIdentityAdministrationClient _identityAdministrationClient;

    public IdentityController(IIdentityAdministrationClient identityAdministrationClient)
    {
        _identityAdministrationClient = identityAdministrationClient;
    }

    [HttpPost("users")]
    [Authorize(Policy = "identity.manage")]
    public async Task<ActionResult<CreateTenantUserResponse>> CreateTenantUserAsync([FromBody] CreateTenantUserRequest request, CancellationToken cancellationToken)
    {
        try
        {
            var result = await _identityAdministrationClient.CreateTenantUserAsync(
                new CreateTenantUserRequestModel(
                    request.TenantId,
                    request.Username,
                    request.Password,
                    request.Email,
                    request.FirstName,
                    request.LastName,
                    request.ClientSecret),
                cancellationToken);

            return Created($"/api/v1/identity/users/{result.UserId}", new CreateTenantUserResponse(result.UserId, result.TenantId, result.ClientId));
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new ProblemDetails
            {
                Title = "Unable to create user",
                Detail = exception.Message,
                Status = StatusCodes.Status409Conflict
            });
        }
        catch (ArgumentException exception)
        {
            return ValidationProblem(detail: exception.Message);
        }
    }

    [HttpPost("token")]
    [AllowAnonymous]
    public async Task<ActionResult<IssueAccessTokenResponse>> IssueAccessTokenAsync([FromBody] IssueAccessTokenRequest request, CancellationToken cancellationToken)
    {
        try
        {
            var token = await _identityAdministrationClient.IssueAccessTokenAsync(
                new AccessTokenRequestModel(
                    request.TenantId,
                    request.GrantType,
                    request.Username,
                    request.Password,
                    request.ClientSecret),
                cancellationToken);

            return Ok(new IssueAccessTokenResponse(
                token.AccessToken,
                token.TokenType,
                token.ExpiresIn,
                token.RefreshToken,
                token.RefreshExpiresIn,
                token.Scope));
        }
        catch (ArgumentException exception)
        {
            return ValidationProblem(detail: exception.Message);
        }
        catch (UnauthorizedAccessException exception)
        {
            return Unauthorized(new ProblemDetails
            {
                Title = "Invalid credentials",
                Detail = exception.Message,
                Status = StatusCodes.Status401Unauthorized
            });
        }
    }

    [HttpPost("secret")]
    [Authorize(Policy = "identity.manage")]
    public async Task<ActionResult<RotateTenantSecretResponse>> RotateTenantSecretAsync([FromBody] RotateTenantSecretRequest request, CancellationToken cancellationToken)
    {
        try
        {
            var result = await _identityAdministrationClient.RotateTenantClientSecretAsync(
                new RotateTenantClientSecretRequestModel(request.TenantId, request.NewSecret),
                cancellationToken);

            return Ok(new RotateTenantSecretResponse(result.TenantId, result.ClientId, result.ClientSecret));
        }
        catch (ArgumentException exception)
        {
            return ValidationProblem(detail: exception.Message);
        }
        catch (InvalidOperationException exception)
        {
            return NotFound(new ProblemDetails
            {
                Title = "Tenant client not found",
                Detail = exception.Message,
                Status = StatusCodes.Status404NotFound
            });
        }
    }
}
