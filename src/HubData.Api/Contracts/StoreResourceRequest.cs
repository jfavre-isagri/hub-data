using Microsoft.AspNetCore.Mvc;

namespace HubData.Api.Contracts;

public sealed class StoreResourceRequest
{
    [FromForm(Name = "humanName")]
    public string HumanName { get; init; } = string.Empty;

    [FromForm(Name = "optionalMetadataJson")]
    public string? OptionalMetadataJson { get; init; }

    [FromForm(Name = "file")]
    public IFormFile File { get; init; } = default!;
}
