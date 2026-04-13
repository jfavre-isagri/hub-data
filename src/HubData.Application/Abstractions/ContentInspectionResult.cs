namespace HubData.Application.Abstractions;

public sealed record ContentInspectionResult(long DecompressedSize, string Signature, string SignatureAlgorithm);
