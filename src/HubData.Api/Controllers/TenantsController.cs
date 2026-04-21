using HubData.Api.Contracts;
using HubData.Application.Abstractions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HubData.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/tenants")]
public sealed class TenantsController : ControllerBase
{
    private readonly IIdentityAdministrationClient _identityAdministrationClient;

    public TenantsController(IIdentityAdministrationClient identityAdministrationClient)
    {
        _identityAdministrationClient = identityAdministrationClient;
    }

    [HttpPost]
    public async Task<ActionResult<CreateTenantResponse>> CreateTenantAsync([FromBody] CreateTenantRequest request, CancellationToken cancellationToken)
    {
        try
        {
            var result = await _identityAdministrationClient.CreateTenantAsync(
                new CreateTenantRequestModel(request.TenantId, request.TenantSecret),
                cancellationToken);

            return Created($"/api/v1/tenants/{result.TenantId}", new CreateTenantResponse(result.TenantId, result.ClientId, result.ClientSecret));
        }
        catch (ArgumentException exception)
        {
            return ValidationProblem(detail: exception.Message);
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new ProblemDetails
            {
                Title = "Unable to create tenant",
                Detail = exception.Message,
                Status = StatusCodes.Status409Conflict
            });
        }
    }

    [HttpPost("{tenantId}/secret:rotate")]
    public async Task<ActionResult<RotateTenantSecretResponse>> RotateTenantSecretAsync(string tenantId, [FromBody] RotateTenantSecretRequest request, CancellationToken cancellationToken)
    {
        try
        {
            var result = await _identityAdministrationClient.RotateTenantClientSecretAsync(
                new RotateTenantClientSecretRequestModel(tenantId, request.CurrentSecret, request.NewSecret),
                cancellationToken);

            return Ok(new RotateTenantSecretResponse(result.TenantId, result.ClientId, result.ClientSecret));
        }
        catch (ArgumentException exception)
        {
            return ValidationProblem(detail: exception.Message);
        }
        catch (UnauthorizedAccessException exception)
        {
            return Unauthorized(new ProblemDetails
            {
                Title = "Invalid tenant secret",
                Detail = exception.Message,
                Status = StatusCodes.Status401Unauthorized
            });
        }
        catch (InvalidOperationException exception)
        {
            return NotFound(new ProblemDetails
            {
                Title = "Tenant not found",
                Detail = exception.Message,
                Status = StatusCodes.Status404NotFound
            });
        }
    }

    [HttpPost("{tenantId}/users")]
    public async Task<ActionResult<AttachUserToTenantResponse>> AttachUserAsync(string tenantId, [FromBody] AttachUserToTenantRequest request, CancellationToken cancellationToken)
    {
        try
        {
            var result = await _identityAdministrationClient.AssignUserToTenantAsync(
                new AssignUserToTenantRequestModel(tenantId, request.TenantSecret, request.UserId, request.Username),
                cancellationToken);

            return Created(
                $"/api/v1/tenants/{tenantId}/users/{result.UserId}",
                new AttachUserToTenantResponse(result.UserId, result.Username, result.TenantId, result.ClientId));
        }
        catch (ArgumentException exception)
        {
            return ValidationProblem(detail: exception.Message);
        }
        catch (UnauthorizedAccessException exception)
        {
            return Unauthorized(new ProblemDetails
            {
                Title = "Invalid tenant secret",
                Detail = exception.Message,
                Status = StatusCodes.Status401Unauthorized
            });
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new ProblemDetails
            {
                Title = "Unable to attach user to tenant",
                Detail = exception.Message,
                Status = StatusCodes.Status409Conflict
            });
        }
    }

    [HttpDelete("{tenantId}")]
    public async Task<IActionResult> DeleteTenantAsync(string tenantId, CancellationToken cancellationToken)
    {
        try
        {
            await _identityAdministrationClient.DeleteTenantAsync(tenantId, cancellationToken);
            return NoContent();
        }
        catch (ArgumentException exception)
        {
            return ValidationProblem(detail: exception.Message);
        }
    }
}