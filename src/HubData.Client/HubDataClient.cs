using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace HubData.Client;

public sealed class HubDataClient
{
    private readonly HttpClient _httpClient;

    public HubDataClient(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public async Task<StoreResourceClientResponse> StoreResourceAsync(
        Stream content,
        string fileName,
        string contentType,
        string humanName,
        IReadOnlyDictionary<string, string>? optionalMetadata,
        CancellationToken cancellationToken)
    {
        using var multipart = new MultipartFormDataContent();
        using var streamContent = new StreamContent(content);
        streamContent.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        multipart.Add(new StringContent(humanName), "humanName");
        multipart.Add(streamContent, "file", fileName);

        if (optionalMetadata is not null && optionalMetadata.Count > 0)
        {
            multipart.Add(new StringContent(JsonSerializer.Serialize(optionalMetadata), Encoding.UTF8, "application/json"), "optionalMetadataJson");
        }

        using var response = await _httpClient.PostAsync("api/v1/resources", multipart, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<StoreResourceClientResponse>(cancellationToken: cancellationToken)
            ?? throw new InvalidOperationException("Unexpected empty response when storing resource.");
    }

    public async Task<CreateAccessGrantClientResponse> CreateAccessGrantAsync(string resourceId, string? consumer, int? ttlMinutes, CancellationToken cancellationToken)
    {
        using var response = await _httpClient.PostAsJsonAsync($"api/v1/resources/{resourceId}/access-grants", new { consumer, ttlMinutes }, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<CreateAccessGrantClientResponse>(cancellationToken: cancellationToken)
            ?? throw new InvalidOperationException("Unexpected empty response when creating access grant.");
    }
}

public sealed record StoreResourceClientResponse(string ResourceId, DateTimeOffset CreatedAtUtc);
public sealed record CreateAccessGrantClientResponse(string ResourceId, string GrantId, string DownloadUrl, DateTimeOffset ExpiresAtUtc);