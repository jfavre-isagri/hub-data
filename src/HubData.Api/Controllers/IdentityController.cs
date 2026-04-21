using HubData.Api.Contracts;
using HubData.Application.Abstractions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HubData.Api.Controllers;

[ApiController]
[Route("api/v1")]
public sealed class IdentityController : ControllerBase
{
    private readonly IIdentityAdministrationClient _identityAdministrationClient;

    public IdentityController(IIdentityAdministrationClient identityAdministrationClient)
    {
        _identityAdministrationClient = identityAdministrationClient;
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
                    request.TenantSecret),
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
        catch (InvalidOperationException exception)
        {
            return Conflict(new ProblemDetails
            {
                Title = "Unable to issue token",
                Detail = exception.Message,
                Status = StatusCodes.Status409Conflict
            });
        }
    }
}
