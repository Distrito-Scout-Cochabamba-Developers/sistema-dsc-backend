using DSC.Application.Interfaces;
using DSC.Domain.Exceptions;

namespace DSC.Application.Files;

/// <summary>
/// Abre un archivo para descarga si la regla de acceso de su propósito lo permite al usuario actual.
/// Orden: existe (404) → regla del propósito (403) → abrir contenido (404 si falta el archivo físico).
/// </summary>
public sealed class DownloadFileQueryHandler(
    IFileStorage storage,
    IFilePurposeRegistry purposes,
    ICurrentUser currentUser
)
{
    /// <returns>El archivo abierto; el llamador debe liberarlo.</returns>
    /// <exception cref="KeyNotFoundException">No existe el archivo (404).</exception>
    /// <exception cref="ResourceAccessDeniedException">La regla del propósito niega el acceso (403).</exception>
    public async Task<FileContent> HandleAsync(
        long fileId,
        CancellationToken cancellationToken = default
    )
    {
        var file =
            await storage.FindAsync(fileId, cancellationToken)
            ?? throw new KeyNotFoundException(IFileStorage.FileNotFoundMessage);

        // Propósito no registrado (retirado o vacío): sin regla que lo permita, se niega (falla cerrado).
        if (
            !purposes.TryGet(file.Purpose, out var purpose)
            || !await purpose.AccessRule.CanReadAsync(file, currentUser, cancellationToken)
        )
            throw new ResourceAccessDeniedException();

        return await storage.OpenReadAsync(fileId, cancellationToken);
    }
}
