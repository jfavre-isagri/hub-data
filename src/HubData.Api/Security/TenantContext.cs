namespace HubData.Api.Security;

public interface ITenantContextAccessor
{
    string? TenantId { get; set; }
    string? Subject { get; set; }
}

public sealed class TenantContextAccessor : ITenantContextAccessor
{
    public string? TenantId { get; set; }
    public string? Subject { get; set; }
}
