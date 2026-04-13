namespace HubData.Infrastructure.Options;

public sealed class VaultOptions
{
    public const string SectionName = "Vault";

    public bool Enabled { get; set; }
    public string VaultAddress { get; set; } = "http://localhost:8200";
    public string Token { get; set; } = "root";
    public string MountPoint { get; set; } = "secret";
    public string PathPrefix { get; set; } = "hub-data";
}
