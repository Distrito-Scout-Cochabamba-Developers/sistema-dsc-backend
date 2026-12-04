using DSC.Application.Files;
using DSC.Application.Interfaces;
using DSC.Domain.Exceptions;

namespace DSC.Application.Commands;

public sealed class UploadFileCommandHandler(IFileStorage storage, ICurrentUser currentUser)
{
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

        return storage.SaveAsync(
            content,
            originalName,
            contentType,
            purpose,
            userId,
            cancellationToken
        );
    }
}
