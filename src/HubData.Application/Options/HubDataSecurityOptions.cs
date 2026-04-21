namespace HubData.Application.Options;

public sealed class HubDataSecurityOptions
{
    public const string SectionName = "HubData:Security";

    public int DefaultAccessGrantTtlMinutes { get; set; } = 15;
    public int DefaultUploadUrlTtlMinutes { get; set; } = 15;
    public string PublicBaseUrl { get; set; } = "http://localhost:8080";
    public string AccessGrantSigningSecretName { get; set; } = "hubdata-access-grant-key";
}
