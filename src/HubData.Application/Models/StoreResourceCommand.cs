namespace HubData.Application.Models;

public sealed record StoreResourceCommand(
    string TenantId,
    string HumanName,
    string FileName,
    string ContentType,
    OptionalMetadata OptionalMetadata,
    Stream Content,
    string RequestedBy);
