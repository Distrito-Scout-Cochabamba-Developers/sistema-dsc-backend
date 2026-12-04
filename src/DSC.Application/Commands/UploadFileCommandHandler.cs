using DSC.Application.Interfaces;
using DSC.Domain.Exceptions;

namespace DSC.Application.Files;

/// <summary>
/// Sube un archivo en nombre del usuario actual. El propósito llega del cliente: si no está registrado se
/// rechaza con <see cref="InvalidFileException"/> (400) antes de tocar el almacenamiento.
/// </summary>
public sealed class UploadFileCommandHandler(
    IFileStorage storage,
    IFilePurposeRegistry purposes,
    ICurrentUser currentUser
)
{
    /// <exception cref="InvalidFileException">Propósito desconocido, o tipo/firma no permitidos (400).</exception>
    /// <exception cref="FileTooLargeException">Supera el límite configurado (413).</exception>
    /// <exception cref="ResourceAccessDeniedException">La sesión no identifica a un usuario (403).</exception>
    public Task<StoredFile> HandleAsync(
        Stream content,
        string originalName,
        string contentType,
        string purpose,
        CancellationToken cancellationToken = default
    )
    {
        if (currentUser.Id is not { } userId)
            throw new ResourceAccessDeniedException();

        if (!purposes.TryGet(purpose, out var filePurpose))
            throw new InvalidFileException("El propósito del archivo no es válido.");

        return storage.SaveAsync(
            content,
            originalName,
            contentType,
            filePurpose.Code,
            userId,
            cancellationToken
        );
    }
}
