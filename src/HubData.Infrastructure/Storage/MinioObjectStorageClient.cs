using HubData.Application.Abstractions;
using HubData.Infrastructure.Options;
using Microsoft.Extensions.Options;
using Minio;
using Minio.DataModel.Args;

namespace HubData.Infrastructure.Storage;

public sealed class MinioObjectStorageClient : ObjectStorageClientBase
{
    private readonly IMinioClient _client;
    private readonly MinioOptions _options;

    public MinioObjectStorageClient(IMinioClient client, IOptions<MinioOptions> options)
    {
        _client = client;
        _options = options.Value;
    }

    public override async Task UploadAsync(string objectKey, Stream content, string contentType, IDictionary<string, string> metadata, CancellationToken cancellationToken)
    {
        await EnsureBucketExistsAsync(cancellationToken);

        var putObjectArgs = new PutObjectArgs()
            .WithBucket(_options.BucketName)
            .WithObject(objectKey)
            .WithStreamData(content)
            .WithObjectSize(content.Length)
            .WithContentType(contentType)
            .WithHeaders(metadata.ToDictionary(kv => $"x-amz-meta-{kv.Key}", kv => kv.Value));

        await _client.PutObjectAsync(putObjectArgs, cancellationToken).ConfigureAwait(false);
    }

    public override async Task<Stream> OpenReadAsync(string objectKey, CancellationToken cancellationToken)
    {
        await EnsureBucketExistsAsync(cancellationToken);

        var output = new MemoryStream();
        var getObjectArgs = new GetObjectArgs()
            .WithBucket(_options.BucketName)
            .WithObject(objectKey)
            .WithCallbackStream(stream => stream.CopyTo(output));

        await _client.GetObjectAsync(getObjectArgs, cancellationToken).ConfigureAwait(false);
        output.Position = 0;
        return output;
    }

    public override async Task DeleteAsync(string objectKey, CancellationToken cancellationToken)
    {
        await EnsureBucketExistsAsync(cancellationToken);

        var removeObjectArgs = new RemoveObjectArgs()
            .WithBucket(_options.BucketName)
            .WithObject(objectKey);

        await _client.RemoveObjectAsync(removeObjectArgs, cancellationToken).ConfigureAwait(false);
    }

    private async Task EnsureBucketExistsAsync(CancellationToken cancellationToken)
    {
        var existsArgs = new BucketExistsArgs().WithBucket(_options.BucketName);
        if (await _client.BucketExistsAsync(existsArgs, cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        var makeBucketArgs = new MakeBucketArgs().WithBucket(_options.BucketName);
        await _client.MakeBucketAsync(makeBucketArgs, cancellationToken).ConfigureAwait(false);
    }
}
