using System.Net.Http.Json;

namespace HubData.Client;

public sealed class HubDataClient
{
    private readonly HttpClient _httpClient;

    public HubDataClient(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public async Task<StoreResourceClientResponse> StoreResourceAsync(
        string fileName,
        string contentType,
        string name,
        IReadOnlyDictionary<string, string>? optionalMetadata,
        CancellationToken cancellationToken)
    {
        using var response = await _httpClient.PostAsJsonAsync(
            "api/v1/resources",
            new
            {
                name,
                fileName,
                contentType,
                metadata = optionalMetadata
            },
            cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<StoreResourceClientResponse>(cancellationToken: cancellationToken)
            ?? throw new InvalidOperationException("Unexpected empty response when storing resource.");
    }

    public async Task<CreateAccessGrantClientResponse> CreateAccessGrantAsync(string resourceId, string? consumer, int? ttlMinutes, CancellationToken cancellationToken)
    {
        using var response = await _httpClient.PostAsJsonAsync($"api/v1/resources/{resourceId}/accesses", new { consumer, ttlMinutes }, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<CreateAccessGrantClientResponse>(cancellationToken: cancellationToken)
            ?? throw new InvalidOperationException("Unexpected empty response when creating access grant.");
    }
}

public sealed record StoreResourceClientResponse(string ResourceId, DateTimeOffset CreatedAtUtc, string UploadUrl);
public sealed record CreateAccessGrantClientResponse(string ResourceId, string GrantId, string DownloadUrl, DateTimeOffset ExpiresAtUtc);