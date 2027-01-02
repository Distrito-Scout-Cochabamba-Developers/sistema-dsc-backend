using DSC.Domain.Repositories;
using Microsoft.Extensions.DependencyInjection;

namespace DSC.Application.Files;

/// <summary>Certificado que respalda un módulo aprobado antes del sistema.</summary>
public static class PriorModuleCertificate
{
    public const string PurposeCode = "PRIOR_MODULE_CERTIFICATE";

    public static FilePurpose Purpose(IServiceScopeFactory scopes) =>
        new(
            PurposeCode,
            [FileTypes.Pdf, .. FileTypes.Images],
            new LinkedCertificateAccessRule<IPriorModuleRecordRepository>(
                scopes,
                (repository, fileId, ct) => repository.FindOwnerByCertificateAsync(fileId, ct)
            )
        );
}
