using DSC.Application.Authorization;
using DSC.Application.Files;
using DSC.Domain.Exceptions;

namespace DSC.Application.Queries;

public sealed class DownloadFileQueryHandler(
    IFileStorage storage,
    IFilePurposeRegistry purposes,
    IResourceAccessGuard access
)
{
    public async Task<FileContent> HandleAsync(
        long fileId,
        CancellationToken cancellationToken = default
    )
    {
        var file =
            await storage.FindAsync(fileId, cancellationToken)
            ?? throw new KeyNotFoundException(IFileStorage.FileNotFoundMessage);

        // Un propósito retirado no tiene regla que lo permita: se niega.
        if (
            !purposes.TryGet(file.Purpose, out var purpose)
            || !await purpose.AccessRule.CanReadAsync(file, access, cancellationToken)
        )
            throw new ResourceAccessDeniedException();

        return await storage.OpenReadAsync(fileId, cancellationToken);
    }
}
