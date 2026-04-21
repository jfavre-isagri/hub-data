namespace HubData.Application.Models;

public sealed record StoreResourceCommand(
    string TenantId,
    string Name,
    string FileName,
    string ContentType,
    OptionalMetadata OptionalMetadata,
    string RequestedBy);
