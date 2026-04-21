namespace HubData.Api.Contracts;

public sealed class StoreResourceRequest
{
    public string Name { get; init; } = string.Empty;
    public string FileName { get; init; } = string.Empty;
    public string ContentType { get; init; } = "application/octet-stream";
    public IReadOnlyDictionary<string, string>? Metadata { get; init; }
}
