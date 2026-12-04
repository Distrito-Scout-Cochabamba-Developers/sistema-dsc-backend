namespace DSC.Application.Files;

/// <summary>Metadatos de un archivo almacenado (el <c>FileAsset</c> registrado).</summary>
public sealed record StoredFile(
    long Id,
    string OriginalName,
    string ContentType,
    long SizeBytes,
    string Sha256Hash,
    string Purpose,
    long? UploadedByUserId
);

/// <summary>Archivo abierto para lectura. El llamador es dueño de <see cref="Content"/> y debe liberarlo.</summary>
public sealed record FileContent(StoredFile File, Stream Content) : IAsyncDisposable
{
    public ValueTask DisposeAsync() => Content.DisposeAsync();
}

/// <summary>
/// Almacenamiento de archivos sobre <c>FileAsset</c>. La implementación actual escribe en disco; otra
/// (blob) puede sustituirla sin cambiar a los consumidores. No autoriza: la regla de acceso de cada
/// propósito (<see cref="IFileAccessRule"/>) la aplica quien expone la descarga.
/// </summary>
public interface IFileStorage
{
    /// <summary>Mensaje del <see cref="KeyNotFoundException"/> cuando el archivo no existe (404).</summary>
    const string FileNotFoundMessage = "El archivo no existe.";

    /// <summary>
    /// Valida el archivo contra la lista blanca del propósito (extensión + Content-Type + firma binaria),
    /// lo guarda con nombre GUID, calcula su SHA-256 en streaming y registra el <c>FileAsset</c>.
    /// Si algo falla no queda ni archivo ni registro.
    /// </summary>
    /// <exception cref="DSC.Domain.Exceptions.InvalidFileException">Tipo no permitido o incoherente (400).</exception>
    /// <exception cref="DSC.Domain.Exceptions.FileTooLargeException">Supera el límite configurado (413).</exception>
    /// <exception cref="ArgumentException">El propósito no está registrado (error de programación).</exception>
    Task<StoredFile> SaveAsync(
        Stream content,
        string originalName,
        string contentType,
        string purpose,
        long uploadedByUserId,
        CancellationToken cancellationToken = default
    );

    /// <summary>Metadatos de un archivo, o <c>null</c> si no existe. No abre el contenido.</summary>
    Task<StoredFile?> FindAsync(long fileId, CancellationToken cancellationToken = default);

    /// <summary>Abre el contenido para lectura secuencial.</summary>
    /// <exception cref="KeyNotFoundException">No existe el registro o falta el archivo físico (404).</exception>
    Task<FileContent> OpenReadAsync(long fileId, CancellationToken cancellationToken = default);
}
