using System.Security.Claims;

namespace HubData.Api.Security;

public static class AuthorizationExtensions
{
    public static bool HasScopeOrRole(this ClaimsPrincipal principal, string scope, string role)
    {
        var scopes = principal.FindFirst("scope")?.Value?.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            ?? Array.Empty<string>();

        var roles = principal.FindAll(ClaimTypes.Role).Select(claim => claim.Value)
            .Concat(principal.FindAll("roles").Select(claim => claim.Value));

        return scopes.Contains(scope, StringComparer.OrdinalIgnoreCase)
            || roles.Contains(role, StringComparer.OrdinalIgnoreCase);
    }
}
