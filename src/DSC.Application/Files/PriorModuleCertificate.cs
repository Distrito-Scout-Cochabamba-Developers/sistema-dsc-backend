using DSC.Application.Authorization;
using DSC.Domain.Repositories;
using Microsoft.Extensions.DependencyInjection;

namespace DSC.Application.Files;

/// <summary>Certificado que respalda un módulo aprobado antes del sistema.</summary>
public static class PriorModuleCertificate
{
    public const string PurposeCode = "PRIOR_MODULE_CERTIFICATE";

    public static FilePurpose Purpose(IServiceScopeFactory scopes) =>
        new(PurposeCode, [FileTypes.Pdf, .. FileTypes.Images], new AccessRule(scopes));

    /// <summary>
    /// Vinculado a un registro: el dirigente dueño y los lectores del historial formativo. Sin vincular:
    /// solo quien lo subió. El propósito es singleton, por eso el repositorio se resuelve en un scope propio.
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
                .ServiceProvider.GetRequiredService<IPriorModuleRecordRepository>()
                .FindOwnerByCertificateAsync(file.Id, cancellationToken);
            return owner is { } personId
                ? access.CanAccess(personId, [.. TrainingHistoryReadRoles.All])
                : access.CanAccess(file.UploadedByPersonId);
        }
    }
}
