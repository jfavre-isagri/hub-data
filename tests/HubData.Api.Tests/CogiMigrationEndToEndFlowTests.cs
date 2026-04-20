using System.Net.Http.Json;
using System.Text;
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

        var signupResponse = await cogiClient.PostAsJsonAsync(
            "/api/v1/identity/users",
            new CreateTenantUserRequest(TenantA, "e2e.user", "Secure#123", "e2e@example.com", "E2E", "User", "cogi-secret"));
        signupResponse.EnsureSuccessStatusCode();

        var userTokenResponse = await cogiClient.PostAsJsonAsync(
            "/api/v1/identity/token",
            new IssueAccessTokenRequest(TenantA, "password", "e2e.user", "Secure#123", null));
        userTokenResponse.EnsureSuccessStatusCode();

        var userToken = await userTokenResponse.Content.ReadFromJsonAsync<IssueAccessTokenResponse>();
        Assert.NotNull(userToken);
        Assert.NotEmpty(userToken.AccessToken);

        var cogiTechnicalTokenResponse = await cogiClient.PostAsJsonAsync(
            "/api/v1/identity/token",
            new IssueAccessTokenRequest(TenantA, "client_credentials", null, null, "cogi-secret"));
        cogiTechnicalTokenResponse.EnsureSuccessStatusCode();

        var cogiTechnicalToken = await cogiTechnicalTokenResponse.Content.ReadFromJsonAsync<IssueAccessTokenResponse>();
        Assert.NotNull(cogiTechnicalToken);
        Assert.NotEmpty(cogiTechnicalToken.AccessToken);

        var rotateSecretResponse = await cogiClient.PostAsJsonAsync(
            "/api/v1/identity/secret",
            new RotateTenantSecretRequest(TenantA, "new-cogi-secret"));
        rotateSecretResponse.EnsureSuccessStatusCode();

        var rotatedSecret = await rotateSecretResponse.Content.ReadFromJsonAsync<RotateTenantSecretResponse>();
        Assert.NotNull(rotatedSecret);
        Assert.Equal(TenantA, rotatedSecret.TenantId);
        Assert.Equal("new-cogi-secret", rotatedSecret.ClientSecret);

        const string payload = "{\"batch\":\"e2e-flow\"}";
        var resourceId = await UploadResourceAsync(cogiClient, "E2E package", "e2e.json", payload);

        var grantResponse = await cogiClient.PostAsJsonAsync(
            $"/api/v1/resources/{resourceId}/access-grants",
            new CreateAccessGrantRequest { Consumer = "bobbee-e2e-consumer", TtlMinutes = 20 });
        grantResponse.EnsureSuccessStatusCode();

        var grant = await grantResponse.Content.ReadFromJsonAsync<CreateAccessGrantResponse>();
        Assert.NotNull(grant);

        var bobbeeTechnicalTokenResponse = await cogiClient.PostAsJsonAsync(
            "/api/v1/identity/token",
            new IssueAccessTokenRequest(TenantA, "client_credentials", null, null, "bobbee-secret"));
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
            $"/api/v1/resources/{resourceId}/access-grants",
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

    private static async Task<string> UploadResourceAsync(HttpClient client, string humanName, string fileName, string payload)
    {
        using var uploadRequest = new MultipartFormDataContent();
        uploadRequest.Add(new StringContent(humanName), "humanName");
        uploadRequest.Add(new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(payload))), "file", fileName);

        var response = await client.PostAsync("/api/v1/resources", uploadRequest);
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
