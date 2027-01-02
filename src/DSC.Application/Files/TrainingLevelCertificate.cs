using DSC.Domain.Repositories;
using Microsoft.Extensions.DependencyInjection;

namespace DSC.Application.Files;

/// <summary>Certificado que respalda un nivel de formación registrado a mano.</summary>
public static class TrainingLevelCertificate
{
    public const string PurposeCode = "TRAINING_LEVEL_CERTIFICATE";

    public static FilePurpose Purpose(IServiceScopeFactory scopes) =>
        new(
            PurposeCode,
            [FileTypes.Pdf, .. FileTypes.Images],
            new LinkedCertificateAccessRule<ILeaderTrainingLevelRepository>(
                scopes,
                (repository, fileId, ct) => repository.FindOwnerByCertificateAsync(fileId, ct)
            )
        );
}
