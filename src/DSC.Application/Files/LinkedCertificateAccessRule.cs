using DSC.Application.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace DSC.Application.Files;

/// <summary>
/// Certificado de un registro manual. Vinculado: el dirigente dueño y los lectores del historial formativo.
/// Sin vincular: solo quien lo subió. El propósito es singleton, por eso el repositorio se resuelve en un
/// scope propio.
/// </summary>
/// <param name="findOwner">El <c>personId</c> del dirigente, o nulo si el archivo no está vinculado.</param>
internal sealed class LinkedCertificateAccessRule<TRepository>(
    IServiceScopeFactory scopes,
    Func<TRepository, long, CancellationToken, Task<long?>> findOwner
) : IFileAccessRule
    where TRepository : notnull
{
    public async Task<bool> CanReadAsync(
        StoredFile file,
        IResourceAccessGuard access,
        CancellationToken cancellationToken = default
    )
    {
        await using var scope = scopes.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<TRepository>();
        return await findOwner(repository, file.Id, cancellationToken) is { } personId
            ? access.CanAccess(personId, [.. TrainingHistoryReadRoles.All])
            : access.CanAccess(file.UploadedByPersonId);
    }
}
