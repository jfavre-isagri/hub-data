namespace HubData.Application.Abstractions;

public interface IObjectStorageClient
{
    Task<string> CreatePresignedUploadUrlAsync(string objectKey, TimeSpan timeToLive, CancellationToken cancellationToken);
    Task<Stream> OpenReadAsync(string objectKey, CancellationToken cancellationToken);
    Task DeleteAsync(string objectKey, CancellationToken cancellationToken);
}

public abstract class ObjectStorageClientBase : IObjectStorageClient
{
    public abstract Task<string> CreatePresignedUploadUrlAsync(string objectKey, TimeSpan timeToLive, CancellationToken cancellationToken);
    public abstract Task<Stream> OpenReadAsync(string objectKey, CancellationToken cancellationToken);
    public abstract Task DeleteAsync(string objectKey, CancellationToken cancellationToken);
}
