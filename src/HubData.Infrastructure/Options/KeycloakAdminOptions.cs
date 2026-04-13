namespace HubData.Infrastructure.Options;

public sealed class KeycloakAdminOptions
{
    public const string SectionName = "Keycloak:Admin";

    public bool Enabled { get; set; } = true;
    public string BaseUrl { get; set; } = "http://localhost:8081";
    public string Realm { get; set; } = "hub-data";
    public string AdminRealm { get; set; } = "master";
    public string AdminClientId { get; set; } = "admin-cli";
    public string? AdminClientSecret { get; set; }
    public string AdminUsername { get; set; } = "admin";
    public string AdminPassword { get; set; } = "admin";
    public string BootstrapClientId { get; set; } = "cogi-isagr-service";
    public string? BootstrapClientSecret { get; set; } = "change-me";
    public string TenantCode { get; set; } = "ISAGR";
}
