namespace DSC.Application.Files;

public sealed record StoredFile(
    long Id,
    string OriginalName,
    string ContentType,
    long SizeBytes,
    string Sha256Hash,
    string Purpose,
    long? UploadedByUserId,
    long? UploadedByPersonId
);

public sealed record FileContent(StoredFile File, Stream Content) : IAsyncDisposable
{
    public ValueTask DisposeAsync() => Content.DisposeAsync();
}

/// <summary>
/// No autoriza: la regla de acceso del propósito la aplica quien expone la descarga.
/// </summary>
public interface IFileStorage
{
    const string FileNotFoundMessage = "El archivo no existe.";

    /// <exception cref="DSC.Domain.Exceptions.InvalidFileException">400</exception>
    /// <exception cref="DSC.Domain.Exceptions.FileTooLargeException">413</exception>
    Task<StoredFile> SaveAsync(
        Stream content,
        string originalName,
        string contentType,
        string purpose,
        long uploadedByUserId,
        CancellationToken cancellationToken = default
    );

    Task<StoredFile?> FindAsync(long fileId, CancellationToken cancellationToken = default);

    /// <exception cref="KeyNotFoundException">Falta el registro o el archivo físico (404).</exception>
    Task<FileContent> OpenReadAsync(long fileId, CancellationToken cancellationToken = default);
}
