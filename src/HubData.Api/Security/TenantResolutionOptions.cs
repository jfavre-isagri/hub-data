namespace HubData.Api.Security;

public sealed class TenantResolutionOptions
{
    public const string SectionName = "Security:TenantResolution";

    public string[] ClaimTypes { get; set; } = ["tenant_id", "isagr_code", "tenant", "client_id"];
    public string[] UserIdentifierClaimTypes { get; set; } = ["preferred_username", "client_id", "sub"];
}
