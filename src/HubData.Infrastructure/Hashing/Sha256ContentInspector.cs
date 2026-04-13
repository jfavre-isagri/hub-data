using System.Security.Cryptography;
using HubData.Application.Abstractions;

namespace HubData.Infrastructure.Hashing;

public sealed class Sha256ContentInspector : ContentInspectorBase
{
    public override async Task<ContentInspectionResult> InspectAsync(Stream content, CancellationToken cancellationToken)
    {
        using var incrementalHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[1024 * 64];
        long total = 0;
        int read;

        while ((read = await content.ReadAsync(buffer.AsMemory(0, buffer.Length), cancellationToken)) > 0)
        {
            total += read;
            incrementalHash.AppendData(buffer, 0, read);
        }

        var hash = Convert.ToHexString(incrementalHash.GetHashAndReset()).ToLowerInvariant();
        return new ContentInspectionResult(total, hash, "SHA-256");
    }
}
