using System.Net.Http.Json;
using HubData.Api.Contracts;
using HubData.Application.Abstractions;
using HubData.Application.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace HubData.Api.Tests;

public sealed class CogiMigrationEndToEndFlowTests : IClassFixture<WebApplicationFactory<Program>>
{
    private const string TenantA = "cogi-tenant-a";

    private readonly WebApplicationFactory<Program> _factory;

    public CogiMigrationEndToEndFlowTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureTestServices(services =>
            {
                services
                    .AddAuthentication(options =>
                    {
                        options.DefaultAuthenticateScheme = TestAuthHandler.SchemeName;
                        options.DefaultChallengeScheme = TestAuthHandler.SchemeName;
                    })
                    .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.SchemeName, _ => { });

                services.AddSingleton<IIdentityAdministrationClient, InMemoryIdentityAdministrationClient>();
                services.AddSingleton<IResourceService, InMemoryAcceptanceResourceService>();
            });

            Environment.SetEnvironmentVariable("Keycloak__Admin__Enabled", "false");
            Environment.SetEnvironmentVariable("Vault__Enabled", "false");
            Environment.SetEnvironmentVariable("HUBDATA_ACCESS_GRANT_KEY", "acceptance-test-key");
        });
    }

    private HttpClient CreateAuthenticatedClient(string tenantId, string subject)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add(TestAuthHandler.TenantHeaderName, tenantId);
        client.DefaultRequestHeaders.Add(TestAuthHandler.SubjectHeaderName, subject);
        return client;
    }

    [Fact]
    public async Task CogiToBobbee_EndToEndFlow_UsesUserAndTechnicalTokens()
    {
        using var cogiClient = CreateAuthenticatedClient(TenantA, "cogi-e2e-bot");
        using var bobbeeClient = _factory.CreateClient();

        var createTenantResponse = await cogiClient.PostAsJsonAsync(
            "/api/v1/tenants",
            new CreateTenantRequest(TenantA, "cogi-secret"));
        createTenantResponse.EnsureSuccessStatusCode();

        var createUserResponse = await cogiClient.PostAsJsonAsync(
            "/api/v1/users",
            new CreateUserRequest("e2e.user", "Secure#123", "e2e@example.com", "E2E", "User"));
        createUserResponse.EnsureSuccessStatusCode();

        var createdUser = await createUserResponse.Content.ReadFromJsonAsync<CreateUserResponse>();
        Assert.NotNull(createdUser);

        var attachUserResponse = await cogiClient.PostAsJsonAsync(
            $"/api/v1/tenants/{TenantA}/users",
            new AttachUserToTenantRequest("cogi-secret", createdUser.UserId, null));
        attachUserResponse.EnsureSuccessStatusCode();

        var userTokenResponse = await cogiClient.PostAsJsonAsync(
            "/api/v1/token",
            new IssueAccessTokenRequest(null, "password", "e2e.user", "Secure#123", null));
        userTokenResponse.EnsureSuccessStatusCode();

        var userToken = await userTokenResponse.Content.ReadFromJsonAsync<IssueAccessTokenResponse>();
        Assert.NotNull(userToken);
        Assert.NotEmpty(userToken.AccessToken);

        var tenantUserTokenResponse = await cogiClient.PostAsJsonAsync(
            "/api/v1/token",
            new IssueAccessTokenRequest(TenantA, "password", "e2e.user", "Secure#123", null));
        tenantUserTokenResponse.EnsureSuccessStatusCode();

        var tenantUserToken = await tenantUserTokenResponse.Content.ReadFromJsonAsync<IssueAccessTokenResponse>();
        Assert.NotNull(tenantUserToken);
        Assert.NotEmpty(tenantUserToken.AccessToken);
        Assert.NotEqual(userToken.AccessToken, tenantUserToken.AccessToken);

        var cogiTechnicalTokenResponse = await cogiClient.PostAsJsonAsync(
            "/api/v1/token",
            new IssueAccessTokenRequest(TenantA, "client_credentials", null, null, "cogi-secret"));
        cogiTechnicalTokenResponse.EnsureSuccessStatusCode();

        var cogiTechnicalToken = await cogiTechnicalTokenResponse.Content.ReadFromJsonAsync<IssueAccessTokenResponse>();
        Assert.NotNull(cogiTechnicalToken);
        Assert.NotEmpty(cogiTechnicalToken.AccessToken);

        var rotateSecretResponse = await cogiClient.PostAsJsonAsync(
            $"/api/v1/tenants/{TenantA}/secret:rotate",
            new RotateTenantSecretRequest("cogi-secret", "new-cogi-secret"));
        rotateSecretResponse.EnsureSuccessStatusCode();

        var rotatedSecret = await rotateSecretResponse.Content.ReadFromJsonAsync<RotateTenantSecretResponse>();
        Assert.NotNull(rotatedSecret);
        Assert.Equal(TenantA, rotatedSecret.TenantId);
        Assert.Equal("new-cogi-secret", rotatedSecret.ClientSecret);

        var oldSecretTokenResponse = await cogiClient.PostAsJsonAsync(
            "/api/v1/token",
            new IssueAccessTokenRequest(TenantA, "client_credentials", null, null, "cogi-secret"));
        Assert.Equal(System.Net.HttpStatusCode.Unauthorized, oldSecretTokenResponse.StatusCode);

        const string payload = "{\"batch\":\"e2e-flow\"}";
        var resourceId = await UploadResourceAsync(cogiClient, "E2E package", "e2e.json", payload);

        var grantResponse = await cogiClient.PostAsJsonAsync(
            $"/api/v1/resources/{resourceId}/accesses",
            new CreateAccessGrantRequest { Consumer = "bobbee-e2e-consumer", TtlMinutes = 20 });
        grantResponse.EnsureSuccessStatusCode();

        var grant = await grantResponse.Content.ReadFromJsonAsync<CreateAccessGrantResponse>();
        Assert.NotNull(grant);

        var bobbeeTechnicalTokenResponse = await cogiClient.PostAsJsonAsync(
            "/api/v1/token",
            new IssueAccessTokenRequest(TenantA, "client_credentials", null, null, "new-cogi-secret"));
        bobbeeTechnicalTokenResponse.EnsureSuccessStatusCode();

        var bobbeeTechnicalToken = await bobbeeTechnicalTokenResponse.Content.ReadFromJsonAsync<IssueAccessTokenResponse>();
        Assert.NotNull(bobbeeTechnicalToken);
        Assert.NotEmpty(bobbeeTechnicalToken.AccessToken);

        var downloadUri = new Uri(grant.DownloadUrl, UriKind.Absolute);
        var downloadResponse = await bobbeeClient.GetAsync(downloadUri.PathAndQuery);
        downloadResponse.EnsureSuccessStatusCode();

        var downloadedPayload = await downloadResponse.Content.ReadAsStringAsync();
        Assert.Equal(payload, downloadedPayload);
    }

    [Fact]
    public async Task CogiToBobbee_EndToEndFlow_DownloadRequiresValidGrantAndMatchingResource()
    {
        using var cogiClient = CreateAuthenticatedClient(TenantA, "cogi-security-bot");
        using var bobbeeClient = _factory.CreateClient();

        var resourceId = await UploadResourceAsync(cogiClient, "Security package", "security.json", "{\"secure\":true}");

        var grantResponse = await cogiClient.PostAsJsonAsync(
            $"/api/v1/resources/{resourceId}/accesses",
            new CreateAccessGrantRequest { Consumer = "bobbee-security", TtlMinutes = 10 });
        grantResponse.EnsureSuccessStatusCode();

        var grant = await grantResponse.Content.ReadFromJsonAsync<CreateAccessGrantResponse>();
        Assert.NotNull(grant);

        var missingGrantResponse = await bobbeeClient.GetAsync($"/api/v1/resources/{resourceId}/download");
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, missingGrantResponse.StatusCode);

        var downloadUri = new Uri(grant.DownloadUrl, UriKind.Absolute);
        var grantToken = ExtractGrantToken(downloadUri);

        var wrongResourceDownloadResponse = await bobbeeClient.GetAsync($"/api/v1/resources/wrong-{resourceId}/download?grant={grantToken}");
        Assert.Equal(System.Net.HttpStatusCode.Forbidden, wrongResourceDownloadResponse.StatusCode);
    }

    private static async Task<string> UploadResourceAsync(HttpClient client, string name, string fileName, string payload)
    {
        var response = await client.PostAsJsonAsync(
            "/api/v1/resources",
            new StoreResourceRequest
            {
                Name = name,
                FileName = fileName,
                ContentType = "application/json",
                Metadata = new Dictionary<string, string> { ["payload"] = payload }
            });
        response.EnsureSuccessStatusCode();

        var body = await response.Content.ReadFromJsonAsync<StoreResourceResponse>();
        Assert.NotNull(body);
        return body.ResourceId;
    }

    private static string ExtractGrantToken(Uri grantUri)
    {
        var query = grantUri.Query.TrimStart('?');
        foreach (var pair in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = pair.Split('=', 2);
            if (parts.Length == 2 && string.Equals(parts[0], "grant", StringComparison.Ordinal))
            {
                return Uri.UnescapeDataString(parts[1]);
            }
        }

        throw new InvalidOperationException("Grant token not found in download URL.");
    }
}
