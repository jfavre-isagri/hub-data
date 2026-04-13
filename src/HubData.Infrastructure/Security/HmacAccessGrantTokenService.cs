using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using HubData.Application.Abstractions;
using HubData.Application.Models;
using HubData.Application.Options;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;

namespace HubData.Infrastructure.Security;

public sealed class HmacAccessGrantTokenService : AccessGrantTokenServiceBase
{
    private readonly ISecretsClient _secretsClient;
    private readonly ISystemClock _clock;
    private readonly HubDataSecurityOptions _options;

    public HmacAccessGrantTokenService(ISecretsClient secretsClient, ISystemClock clock, IOptions<HubDataSecurityOptions> options)
    {
        _secretsClient = secretsClient;
        _clock = clock;
        _options = options.Value;
    }

    public override async Task<string> CreateTokenAsync(AccessGrantRecord grant, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.SerializeToUtf8Bytes(new AccessGrantTokenPayload(grant.GrantId, grant.TenantId, grant.ResourceId, grant.ExpiresAtUtc));
        var encodedPayload = WebEncoders.Base64UrlEncode(payload);
        var signature = await SignAsync(encodedPayload, cancellationToken);
        return $"{encodedPayload}.{WebEncoders.Base64UrlEncode(signature)}";
    }

    public override async Task<AccessGrantTokenPayload> ValidateTokenAsync(string token, CancellationToken cancellationToken)
    {
        var parts = token.Split('.', 2);
        if (parts.Length != 2)
        {
            throw new InvalidOperationException("Malformed access grant token.");
        }

        byte[] providedSignature;
        byte[] expectedSignature;

        try
        {
            providedSignature = WebEncoders.Base64UrlDecode(parts[1]);
            expectedSignature = await SignAsync(parts[0], cancellationToken);
        }
        catch (FormatException)
        {
            throw new InvalidOperationException("Malformed access grant token signature.");
        }

        if (!CryptographicOperations.FixedTimeEquals(providedSignature, expectedSignature))
        {
            throw new InvalidOperationException("Invalid access grant token signature.");
        }

        var payload = JsonSerializer.Deserialize<AccessGrantTokenPayload>(WebEncoders.Base64UrlDecode(parts[0]))
            ?? throw new InvalidOperationException("Invalid access grant token payload.");

        if (payload.ExpiresAtUtc <= _clock.UtcNow)
        {
            throw new InvalidOperationException("Access grant token has expired.");
        }

        return payload;
    }

    private async Task<byte[]> SignAsync(string payload, CancellationToken cancellationToken)
    {
        var secret = await _secretsClient.GetSecretAsync(_options.AccessGrantSigningSecretName, cancellationToken)
            ?? throw new InvalidOperationException("Access grant signing secret is missing.");

        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        return hmac.ComputeHash(Encoding.UTF8.GetBytes(payload));
    }
}
