namespace HubData.Application.Models;

public sealed record CreateAccessGrantCommand(string ResourceId, string TenantId, string RequestedBy, string? Consumer, TimeSpan? TimeToLive);
