using System.Security.Claims;

namespace HubData.Api.Security;

public static class AuthorizationExtensions
{
    public static bool HasScopeOrRole(this ClaimsPrincipal principal, string scope, string role)
        => principal.HasAnyScopeOrRole([scope], [role]);

    public static bool HasAnyScopeOrRole(this ClaimsPrincipal principal, IEnumerable<string> scopesToMatch, IEnumerable<string> rolesToMatch)
    {
        var scopes = principal.FindFirst("scope")?.Value?.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            ?? Array.Empty<string>();

        var roles = principal.FindAll(ClaimTypes.Role).Select(claim => claim.Value)
            .Concat(principal.FindAll("roles").Select(claim => claim.Value));

        return scopesToMatch.Any(scope => scopes.Contains(scope, StringComparer.OrdinalIgnoreCase))
            || rolesToMatch.Any(role => roles.Contains(role, StringComparer.OrdinalIgnoreCase));
    }
}
