using Microsoft.AspNetCore.Mvc.Testing;

namespace HubData.Api.Tests;

public sealed class HealthEndpointTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public HealthEndpointTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory.WithWebHostBuilder(_ =>
        {
            Environment.SetEnvironmentVariable("Keycloak__Admin__Enabled", "false");
            Environment.SetEnvironmentVariable("Vault__Enabled", "false");
            Environment.SetEnvironmentVariable("HUBDATA_ACCESS_GRANT_KEY", "integration-test-key");
        });
    }

    [Fact]
    public async Task LiveHealthEndpoint_ReturnsSuccess()
    {
        using var client = _factory.CreateClient();
        using var response = await client.GetAsync("/health/live");

        response.EnsureSuccessStatusCode();
    }
}