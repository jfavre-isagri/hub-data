using HubData.Application.Abstractions;
using HubData.Application.Models;
using HubData.Application.Options;
using HubData.Infrastructure.Security;
using Microsoft.Extensions.Options;

namespace HubData.Infrastructure.Tests;

public sealed class HmacAccessGrantTokenServiceTests
{
    [Fact]
    public async Task CreateAndValidateToken_RoundTripsPayload()
    {
        var service = new HmacAccessGrantTokenService(new FakeSecretsClient(), new FakeClock(), Microsoft.Extensions.Options.Options.Create(new HubDataSecurityOptions()));
        var grant = new AccessGrantRecord("grant-1", "tenant-a", "resource-1", new DateTimeOffset(2026, 4, 13, 10, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 4, 13, 10, 15, 0, TimeSpan.Zero), "tester", "bobbee", false, null);

        var token = await service.CreateTokenAsync(grant, CancellationToken.None);
        var payload = await service.ValidateTokenAsync(token, CancellationToken.None);

        Assert.Equal("grant-1", payload.GrantId);
        Assert.Equal("tenant-a", payload.TenantId);
        Assert.Equal("resource-1", payload.ResourceId);
    }

    [Fact]
    public async Task ValidateToken_RejectsExpiredToken()
    {
        var service = new HmacAccessGrantTokenService(new FakeSecretsClient(), new FakeClock(), Microsoft.Extensions.Options.Options.Create(new HubDataSecurityOptions()));
        var expiredGrant = new AccessGrantRecord("grant-2", "tenant-a", "resource-2", new DateTimeOffset(2026, 4, 13, 9, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 4, 13, 9, 1, 0, TimeSpan.Zero), "tester", null, false, null);
        var token = await service.CreateTokenAsync(expiredGrant, CancellationToken.None);

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.ValidateTokenAsync(token, CancellationToken.None));
    }

    private sealed class FakeSecretsClient : SecretsClientBase
    {
        public override Task<string?> GetSecretAsync(string secretName, CancellationToken cancellationToken) => Task.FromResult<string?>("test-signing-key");
    }

    private sealed class FakeClock : SystemClockBase
    {
        public override DateTimeOffset UtcNow => new(2026, 4, 13, 10, 0, 0, TimeSpan.Zero);
    }
}