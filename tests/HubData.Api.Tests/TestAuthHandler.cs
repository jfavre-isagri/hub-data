using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace HubData.Api.Tests;

public sealed class TestAuthHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    public const string SchemeName = "Test";
    public const string TenantHeaderName = "X-Test-Tenant";
    public const string SubjectHeaderName = "X-Test-Subject";

    public TestAuthHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder)
        : base(options, logger, encoder)
    {
    }

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var tenantId = Request.Headers.TryGetValue(TenantHeaderName, out var tenantValues)
            ? tenantValues.ToString()
            : "test-tenant";

        var subject = Request.Headers.TryGetValue(SubjectHeaderName, out var subjectValues)
            ? subjectValues.ToString()
            : "test-user";

        var claims = new List<Claim>
        {
            new("scope", "hub.resources.write hub.resources.read hub.resources.grant hub.resources.delete"),
            new(ClaimTypes.Role, "hub-admin"),
            new("tenant_id", tenantId),
            new("preferred_username", subject)
        };

        var identity = new ClaimsIdentity(claims, SchemeName);
        var principal = new ClaimsPrincipal(identity);
        var ticket = new AuthenticationTicket(principal, SchemeName);
        return Task.FromResult(AuthenticateResult.Success(ticket));
    }
}