using HubData.Api.Contracts;
using HubData.Application.Abstractions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HubData.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/users")]
public sealed class UsersController : ControllerBase
{
    private readonly IIdentityAdministrationClient _identityAdministrationClient;

    public UsersController(IIdentityAdministrationClient identityAdministrationClient)
    {
        _identityAdministrationClient = identityAdministrationClient;
    }

    [HttpPost]
    public async Task<ActionResult<CreateUserResponse>> CreateUserAsync([FromBody] CreateUserRequest request, CancellationToken cancellationToken)
    {
        try
        {
            var result = await _identityAdministrationClient.CreateUserAsync(
                new CreateUserRequestModel(request.Username, request.Password, request.Email, request.FirstName, request.LastName),
                cancellationToken);

            return Created($"/api/v1/users/{result.UserId}", new CreateUserResponse(result.UserId, result.Username));
        }
        catch (ArgumentException exception)
        {
            return ValidationProblem(detail: exception.Message);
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
    }
}