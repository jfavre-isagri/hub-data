using System.Text.Json;
using HubData.Api.Contracts;
using HubData.Api.Security;
using HubData.Application.Models;
using HubData.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HubData.Api.Controllers;

[ApiController]
[Route("api/v1/resources")]
public sealed class ResourcesController : ControllerBase
{
    private readonly IResourceService _resourceService;
    private readonly ITenantContextAccessor _tenantContextAccessor;

    public ResourcesController(IResourceService resourceService, ITenantContextAccessor tenantContextAccessor)
    {
        _resourceService = resourceService;
        _tenantContextAccessor = tenantContextAccessor;
    }

    [HttpPost]
    [Authorize(Policy = "resources.write")]
    [RequestSizeLimit(1024L * 1024L * 1024L)]
    public async Task<ActionResult<StoreResourceResponse>> StoreAsync([FromForm] StoreResourceRequest request, CancellationToken cancellationToken)
    {
        if (_tenantContextAccessor.TenantId is null)
        {
            return Forbid();
        }

        var optionalMetadata = ParseOptionalMetadata(request.OptionalMetadataJson);
        await using var content = request.File.OpenReadStream();
        var result = await _resourceService.StoreAsync(
            new StoreResourceCommand(
                _tenantContextAccessor.TenantId,
                request.HumanName,
                request.File.FileName,
                request.File.ContentType,
                optionalMetadata,
                content,
                _tenantContextAccessor.Subject ?? "unknown"),
            cancellationToken);

        return Created($"/api/v1/resources/{result.ResourceId}", new StoreResourceResponse(result.ResourceId, result.CreatedAtUtc));
    }

    [HttpPost("{resourceId}/access-grants")]
    [Authorize(Policy = "resources.grant")]
    public async Task<ActionResult<CreateAccessGrantResponse>> CreateAccessGrantAsync(string resourceId, [FromBody] CreateAccessGrantRequest request, CancellationToken cancellationToken)
    {
        if (_tenantContextAccessor.TenantId is null)
        {
            return Forbid();
        }

        TimeSpan? ttl = request.TtlMinutes.HasValue ? TimeSpan.FromMinutes(request.TtlMinutes.Value) : null;
        var result = await _resourceService.CreateAccessGrantAsync(
            new CreateAccessGrantCommand(resourceId, _tenantContextAccessor.TenantId, _tenantContextAccessor.Subject ?? "unknown", request.Consumer, ttl),
            cancellationToken);

        return Ok(new CreateAccessGrantResponse(result.ResourceId, result.GrantId, result.DownloadUrl, result.ExpiresAtUtc));
    }

    [HttpGet("{resourceId}/download")]
    [AllowAnonymous]
    public async Task<IActionResult> DownloadAsync(string resourceId, [FromQuery(Name = "grant")] string accessGrantToken, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(accessGrantToken))
        {
            return ValidationProblem(detail: "The access grant token is required.");
        }

        var result = await _resourceService.DownloadAsync(accessGrantToken, cancellationToken);
        if (!string.Equals(result.ResourceId, resourceId, StringComparison.Ordinal))
        {
            return Forbid();
        }

        HttpContext.Response.ContentLength = result.DecompressedSize;
        return File(result.Content, result.ContentType, result.FileName, enableRangeProcessing: true);
    }

    [HttpDelete("{resourceId}")]
    [Authorize(Policy = "resources.delete")]
    public async Task<IActionResult> DeleteAsync(string resourceId, CancellationToken cancellationToken)
    {
        if (_tenantContextAccessor.TenantId is null)
        {
            return Forbid();
        }

        await _resourceService.DeleteAsync(_tenantContextAccessor.TenantId, resourceId, cancellationToken);
        return NoContent();
    }

    [HttpGet]
    [Authorize(Policy = "resources.read")]
    public async Task<ActionResult<ListResourcesResponse>> ListResourcesAsync(CancellationToken cancellationToken)
    {
        if (_tenantContextAccessor.TenantId is null)
        {
            return Forbid();
        }

        var resources = await _resourceService.ListResourcesAsync(_tenantContextAccessor.TenantId, cancellationToken);
        var summary = resources.Select(r => new ResourceSummary(
            r.ResourceId,
            r.HumanName,
            r.OriginalFileName,
            r.DecompressedSize,
            r.CreatedAtUtc
        )).ToList();

        return Ok(new ListResourcesResponse(summary));
    }

    [HttpGet("{resourceId}/access-grants")]
    [Authorize(Policy = "resources.read")]
    public async Task<ActionResult<ListAccessGrantsResponse>> ListAccessGrantsAsync(string resourceId, CancellationToken cancellationToken)
    {
        if (_tenantContextAccessor.TenantId is null)
        {
            return Forbid();
        }

        var grants = await _resourceService.ListAccessGrantsAsync(_tenantContextAccessor.TenantId, resourceId, cancellationToken);
        var summary = grants.Select(g => new AccessGrantSummary(
            g.GrantId,
            g.Consumer ?? "unknown",
            g.CreatedAtUtc,
            g.ExpiresAtUtc,
            g.Consumed
        )).ToList();

        return Ok(new ListAccessGrantsResponse(summary));
    }

    private static OptionalMetadata ParseOptionalMetadata(string? optionalMetadataJson)
    {
        if (string.IsNullOrWhiteSpace(optionalMetadataJson))
        {
            return OptionalMetadata.Empty;
        }

        var data = JsonSerializer.Deserialize<Dictionary<string, string>>(optionalMetadataJson);
        return new OptionalMetadata(data ?? new Dictionary<string, string>());
    }
}
