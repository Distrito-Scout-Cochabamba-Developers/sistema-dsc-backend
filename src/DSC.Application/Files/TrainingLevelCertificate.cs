using DSC.Application.Authorization;
using DSC.Domain.Repositories;
using Microsoft.Extensions.DependencyInjection;

namespace DSC.Application.Files;

/// <summary>Certificado que respalda un nivel de formación registrado a mano.</summary>
public static class TrainingLevelCertificate
{
    public const string PurposeCode = "TRAINING_LEVEL_CERTIFICATE";

    public static FilePurpose Purpose(IServiceScopeFactory scopes) =>
        new(PurposeCode, [FileTypes.Pdf, .. FileTypes.Images], new AccessRule(scopes));

    /// <summary>
    /// Vinculado a un nivel, vigente o retirado: el dirigente dueño y los lectores del historial formativo.
    /// Sin vincular: solo quien lo subió. El propósito es singleton, por eso el repositorio se resuelve en
    /// un scope propio.
    /// </summary>
    private sealed class AccessRule(IServiceScopeFactory scopes) : IFileAccessRule
    {
        public async Task<bool> CanReadAsync(
            StoredFile file,
            IResourceAccessGuard access,
            CancellationToken cancellationToken = default
        )
        {
            await using var scope = scopes.CreateAsyncScope();
            var owner = await scope
                .ServiceProvider.GetRequiredService<ILeaderTrainingLevelRepository>()
                .FindOwnerByCertificateAsync(file.Id, cancellationToken);
            return owner is { } personId
                ? access.CanAccess(personId, [.. TrainingHistoryReadRoles.All])
                : access.CanAccess(file.UploadedByPersonId);
        }
    }
}
