namespace HubData.Application.Abstractions;

public interface IObjectStorageClient
{
    Task UploadAsync(string objectKey, Stream content, string contentType, IDictionary<string, string> metadata, CancellationToken cancellationToken);
    Task<Stream> OpenReadAsync(string objectKey, CancellationToken cancellationToken);
    Task DeleteAsync(string objectKey, CancellationToken cancellationToken);
}

public abstract class ObjectStorageClientBase : IObjectStorageClient
{
    public abstract Task UploadAsync(string objectKey, Stream content, string contentType, IDictionary<string, string> metadata, CancellationToken cancellationToken);
    public abstract Task<Stream> OpenReadAsync(string objectKey, CancellationToken cancellationToken);
    public abstract Task DeleteAsync(string objectKey, CancellationToken cancellationToken);
}
