using System.IO.Compression;
using HubData.Application.Abstractions;

namespace HubData.Infrastructure.Compression;

public sealed class GzipCompressionService : CompressionServiceBase
{
    public override string AlgorithmName => "gzip";

    public override async Task CompressAsync(Stream source, Stream destination, CancellationToken cancellationToken)
    {
        await using var gzip = new GZipStream(destination, CompressionLevel.SmallestSize, leaveOpen: true);
        await source.CopyToAsync(gzip, cancellationToken);
        await gzip.FlushAsync(cancellationToken);
    }

    public override Stream OpenDecompressionStream(Stream source)
        => new GZipStream(source, CompressionMode.Decompress, leaveOpen: false);
}
