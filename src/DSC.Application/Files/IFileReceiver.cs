using DSC.Domain.Entities;

namespace DSC.Application.Files;

/// <summary>Archivo validado cuyos bytes ya están guardados, pero que todavía no tiene registro.</summary>
public sealed record ReceivedFile(
    string StorageKey,
    string OriginalName,
    string ContentType,
    string Purpose,
    long SizeBytes,
    string Sha256Hash,
    long UploadedByUserId
)
{
    /// <summary>Registro nuevo en cada llamada: un reintento de la transacción no reutiliza el anterior.</summary>
    public FileAsset ToAsset() =>
        new()
        {
            OriginalName = OriginalName,
            StoragePath = StorageKey,
            MimeType = ContentType,
            Purpose = Purpose,
            FileSizeBytes = SizeBytes,
            Sha256Hash = Sha256Hash,
            UploadedByUserId = UploadedByUserId,
        };
}

/// <summary>
/// Recibe archivos cuyo registro se guarda después, dentro de la transacción de quien los usa. Así los bytes se
/// escriben sin mantener bloqueos en la base de datos.
/// </summary>
public interface IFileReceiver
{
    /// <exception cref="DSC.Domain.Exceptions.InvalidFileException">400</exception>
    /// <exception cref="DSC.Domain.Exceptions.FileTooLargeException">413</exception>
    Task<ReceivedFile> ReceiveAsync(
        Stream content,
        string originalName,
        string contentType,
        string purpose,
        long uploadedByUserId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Borra los bytes de un archivo que no llegó a registrarse. Si está registrado, o no se puede saber, los
    /// conserva. No lanza, para no ocultar el error que llevó a descartarlo.
    /// </summary>
    Task DiscardAsync(ReceivedFile file);
}
