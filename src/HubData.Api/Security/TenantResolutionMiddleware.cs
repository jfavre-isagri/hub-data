using Microsoft.Extensions.Options;

namespace HubData.Api.Security;

public sealed class TenantResolutionMiddleware
{
    private readonly RequestDelegate _next;

    public TenantResolutionMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context, ITenantContextAccessor tenantContextAccessor, IOptions<TenantResolutionOptions> options)
    {
        if (context.User.Identity?.IsAuthenticated == true)
        {
            tenantContextAccessor.TenantId = options.Value.ClaimTypes
                .SelectMany(claimType => context.User.FindAll(claimType))
                .Select(claim => claim.Value)
                .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));

            tenantContextAccessor.Subject = options.Value.UserIdentifierClaimTypes
                .SelectMany(claimType => context.User.FindAll(claimType))
                .Select(claim => claim.Value)
                .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));
        }

        await _next(context);
    }
}
