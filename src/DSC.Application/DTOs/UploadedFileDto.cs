namespace DSC.Application.DTOs;

/// <summary>Archivo recién subido: <see cref="Id"/> es el del <c>FileAsset</c>.</summary>
public sealed record UploadedFileDto(
    long Id,
    string OriginalName,
    string ContentType,
    long SizeBytes
);
