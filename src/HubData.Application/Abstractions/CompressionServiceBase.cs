namespace HubData.Application.Abstractions;

public interface ICompressionService
{
    string AlgorithmName { get; }
    Task CompressAsync(Stream source, Stream destination, CancellationToken cancellationToken);
    Stream OpenDecompressionStream(Stream source);
}

public abstract class CompressionServiceBase : ICompressionService
{
    public abstract string AlgorithmName { get; }
    public abstract Task CompressAsync(Stream source, Stream destination, CancellationToken cancellationToken);
    public abstract Stream OpenDecompressionStream(Stream source);
}
