using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HubData.Api.Contracts;

namespace HubData.Api.Tests;

public sealed class DockerInfrastructureAcceptanceFlowTests
{
    private static readonly Uri ApiBaseUri = new(Environment.GetEnvironmentVariable("HUBDATA_DOCKER_BASE_URL") ?? "http://localhost:8080", UriKind.Absolute);
    private static readonly Uri KeycloakBaseUri = new(Environment.GetEnvironmentVariable("HUBDATA_KEYCLOAK_BASE_URL") ?? "http://localhost:8081", UriKind.Absolute);
    private static readonly string Realm = Environment.GetEnvironmentVariable("HUBDATA_KEYCLOAK_REALM") ?? "hub-data";
    private static readonly string BootstrapClientId = Environment.GetEnvironmentVariable("HUBDATA_BOOTSTRAP_CLIENT_ID") ?? "cogi-isagr-service";
    private static readonly string BootstrapClientSecret = Environment.GetEnvironmentVariable("HUBDATA_BOOTSTRAP_CLIENT_SECRET") ?? "change-me";

    [Fact]
    [Trait("Category", "DockerAcceptance")]
    public async Task RealInfra_FullAcceptanceFlow_WorksAgainstDockerStack()
    {
        using var apiClient = new HttpClient { BaseAddress = ApiBaseUri };
        using var keycloakClient = new HttpClient { BaseAddress = KeycloakBaseUri };

        await WaitForHealthyApiAsync(apiClient, TimeSpan.FromMinutes(2));

        var bootstrapToken = await RequestClientCredentialsTokenAsync(
            keycloakClient,
            Realm,
            BootstrapClientId,
            BootstrapClientSecret);

        var tenantId = $"e2e-{Guid.NewGuid():N}";
        var username = $"user-{Guid.NewGuid():N}";
        const string password = "P@ssword-123";
        var tenantClientSecret = $"secret-{Guid.NewGuid():N}";

        var createTenantResponse = await PostAsJsonWithBearerWithRetryAsync(
            apiClient,
            "/api/v1/tenants",
            new CreateTenantRequest(tenantId, tenantClientSecret),
            bootstrapToken,
            TimeSpan.FromSeconds(45));
        createTenantResponse.EnsureSuccessStatusCode();

        var createUserResponse = await PostAsJsonWithBearerWithRetryAsync(
            apiClient,
            "/api/v1/users",
            new CreateUserRequest(username, password, $"{username}@example.com", "Docker", "Acceptance"),
            bootstrapToken,
            TimeSpan.FromSeconds(45));
        createUserResponse.EnsureSuccessStatusCode();

        var createdUser = await createUserResponse.Content.ReadFromJsonAsync<CreateUserResponse>();
        Assert.NotNull(createdUser);

        var attachUserResponse = await PostAsJsonWithBearerWithRetryAsync(
            apiClient,
            $"/api/v1/tenants/{tenantId}/users",
            new AttachUserToTenantRequest(tenantClientSecret, createdUser.UserId, null),
            bootstrapToken,
            TimeSpan.FromSeconds(45));
        attachUserResponse.EnsureSuccessStatusCode();

        var passwordTokenResponse = await apiClient.PostAsJsonAsync(
            "/api/v1/token",
            new IssueAccessTokenRequest(
                null,
                "password",
                username,
                password,
                null));
        passwordTokenResponse.EnsureSuccessStatusCode();

        var passwordToken = await passwordTokenResponse.Content.ReadFromJsonAsync<IssueAccessTokenResponse>();
        Assert.NotNull(passwordToken);
        Assert.NotEmpty(passwordToken.AccessToken);

        var tenantPasswordTokenResponse = await apiClient.PostAsJsonAsync(
            "/api/v1/token",
            new IssueAccessTokenRequest(
                tenantId,
                "password",
                username,
                password,
                null));
        tenantPasswordTokenResponse.EnsureSuccessStatusCode();

        var technicalTokenResponse = await apiClient.PostAsJsonAsync(
            "/api/v1/token",
            new IssueAccessTokenRequest(
                tenantId,
                "client_credentials",
                null,
                null,
                tenantClientSecret));
        technicalTokenResponse.EnsureSuccessStatusCode();

        var technicalToken = await technicalTokenResponse.Content.ReadFromJsonAsync<IssueAccessTokenResponse>();
        Assert.NotNull(technicalToken);
        Assert.NotEmpty(technicalToken.AccessToken);

        const string payload = "{\"migration\":\"docker-acceptance\",\"resources\":[1,2,3]}";
        var resourceId = await UploadResourceAsync(apiClient, technicalToken.AccessToken, payload);

        var grantResponse = await PostAsJsonWithBearerAsync(
            apiClient,
            $"/api/v1/resources/{resourceId}/accesses",
            new CreateAccessGrantRequest
            {
                Consumer = "bobbee-docker-worker",
                TtlMinutes = 10
            },
            technicalToken.AccessToken);
        grantResponse.EnsureSuccessStatusCode();

        var grant = await grantResponse.Content.ReadFromJsonAsync<CreateAccessGrantResponse>();
        Assert.NotNull(grant);
        Assert.Equal(resourceId, grant.ResourceId);

        using var anonymousClient = new HttpClient { BaseAddress = ApiBaseUri };
        var downloadPathAndQuery = new Uri(grant.DownloadUrl, UriKind.Absolute).PathAndQuery;

        var firstDownload = await anonymousClient.GetAsync(downloadPathAndQuery);
        firstDownload.EnsureSuccessStatusCode();
        var downloadedContent = await firstDownload.Content.ReadAsStringAsync();
        Assert.Equal(payload, downloadedContent);

        var secondDownload = await anonymousClient.GetAsync(downloadPathAndQuery);
        Assert.False(secondDownload.IsSuccessStatusCode);

        var deleteRequest = new HttpRequestMessage(HttpMethod.Delete, $"/api/v1/resources/{resourceId}");
        deleteRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", technicalToken.AccessToken);
        var deleteResponse = await apiClient.SendAsync(deleteRequest);
        Assert.Equal(System.Net.HttpStatusCode.NoContent, deleteResponse.StatusCode);
    }

    [Fact]
    [Trait("Category", "DockerAcceptance")]
    public async Task RealInfra_HealthEndpoints_AreAvailable()
    {
        using var apiClient = new HttpClient { BaseAddress = ApiBaseUri };

        await WaitForHealthyApiAsync(apiClient, TimeSpan.FromMinutes(2));

        var live = await apiClient.GetAsync("/health/live");
        live.EnsureSuccessStatusCode();
        Assert.True(live.IsSuccessStatusCode);

        var ready = await apiClient.GetAsync("/health/ready");
        ready.EnsureSuccessStatusCode();
        Assert.True(ready.IsSuccessStatusCode);
    }

    private static async Task<string> UploadResourceAsync(HttpClient apiClient, string bearerToken, string payload)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/resources")
        {
            Content = JsonContent.Create(new StoreResourceRequest
            {
                Name = "Docker acceptance package",
                FileName = "docker-flow.json",
                ContentType = "application/json",
                Metadata = new Dictionary<string, string>
                {
                    ["source"] = "docker-e2e",
                    ["payload"] = payload
                }
            })
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearerToken);

        var response = await apiClient.SendAsync(request);
        response.EnsureSuccessStatusCode();

        var stored = await response.Content.ReadFromJsonAsync<StoreResourceResponse>();
        Assert.NotNull(stored);
        return stored.ResourceId;
    }

    private static async Task<HttpResponseMessage> PostAsJsonWithBearerAsync<T>(HttpClient client, string path, T body, string bearerToken)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path)
        {
            Content = JsonContent.Create(body)
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearerToken);
        return await client.SendAsync(request);
    }

    private static async Task<HttpResponseMessage> PostAsJsonWithBearerWithRetryAsync<T>(
        HttpClient client,
        string path,
        T body,
        string bearerToken,
        TimeSpan timeout)
    {
        var startedAt = DateTimeOffset.UtcNow;
        while (DateTimeOffset.UtcNow - startedAt < timeout)
        {
            var attempt = await PostAsJsonWithBearerAsync(client, path, body, bearerToken);
            if (!IsTransientJwtKeyMiss(attempt))
            {
                return attempt;
            }

            attempt.Dispose();
            await Task.Delay(TimeSpan.FromSeconds(2));
        }

        throw new TimeoutException($"JWT signing keys were not available for authenticated endpoint {path} within {timeout.TotalSeconds} seconds.");
    }

    private static bool IsTransientJwtKeyMiss(HttpResponseMessage response)
    {
        if (response.StatusCode != System.Net.HttpStatusCode.Unauthorized)
        {
            return false;
        }

        var challenge = string.Join("; ", response.Headers.WwwAuthenticate);
        return challenge.Contains("signature key was not found", StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<string> RequestClientCredentialsTokenAsync(HttpClient keycloakClient, string realm, string clientId, string clientSecret)
    {
        using var tokenRequest = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "client_credentials",
            ["client_id"] = clientId,
            ["client_secret"] = clientSecret
        });

        var tokenResponse = await keycloakClient.PostAsync($"/realms/{realm}/protocol/openid-connect/token", tokenRequest);
        tokenResponse.EnsureSuccessStatusCode();

        using var document = JsonDocument.Parse(await tokenResponse.Content.ReadAsStringAsync());
        var accessToken = document.RootElement.GetProperty("access_token").GetString();
        if (string.IsNullOrWhiteSpace(accessToken))
        {
            throw new InvalidOperationException("Keycloak did not return an access_token.");
        }

        return accessToken;
    }

    private static async Task WaitForHealthyApiAsync(HttpClient apiClient, TimeSpan timeout)
    {
        var startedAt = DateTimeOffset.UtcNow;
        Exception? lastException = null;

        while (DateTimeOffset.UtcNow - startedAt < timeout)
        {
            try
            {
                using var response = await apiClient.GetAsync("/health/ready");
                if (response.IsSuccessStatusCode)
                {
                    return;
                }
            }
            catch (Exception exception)
            {
                lastException = exception;
            }

            await Task.Delay(TimeSpan.FromSeconds(2));
        }

        throw new TimeoutException(
            $"The dockerized API did not become ready at {apiClient.BaseAddress} within {timeout.TotalSeconds} seconds.",
            lastException);
    }
}
