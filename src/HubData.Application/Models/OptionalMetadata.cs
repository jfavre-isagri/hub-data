namespace HubData.Application.Models;

public sealed record OptionalMetadata(IReadOnlyDictionary<string, string> Values)
{
    public static OptionalMetadata Empty { get; } = new(new Dictionary<string, string>());
}
