namespace HubData.Api.Contracts;

public sealed class CreateAccessGrantRequest
{
    public string? Consumer { get; init; }
    public int? TtlMinutes { get; init; }
}
