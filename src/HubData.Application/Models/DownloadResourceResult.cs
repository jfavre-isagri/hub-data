namespace HubData.Application.Models;

public sealed record DownloadResourceResult(string ResourceId, Stream Content, string FileName, string ContentType, long DecompressedSize);
