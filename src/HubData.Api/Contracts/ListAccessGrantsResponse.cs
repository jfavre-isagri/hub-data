namespace HubData.Api.Contracts;

public sealed record ListAccessGrantsResponse(IEnumerable<AccessGrantSummary> AccessGrants);

public sealed record AccessGrantSummary(
    string GrantId,
    string Consumer,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset ExpiresAtUtc,
    bool Consumed);
