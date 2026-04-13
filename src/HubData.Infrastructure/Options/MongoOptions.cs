namespace HubData.Infrastructure.Options;

public sealed class MongoOptions
{
    public const string SectionName = "Mongo";

    public string ConnectionString { get; set; } = "mongodb://localhost:27017";
    public string DatabaseName { get; set; } = "hubdata";
    public string ResourcesCollectionName { get; set; } = "resources";
    public string AccessGrantsCollectionName { get; set; } = "accessGrants";
}
