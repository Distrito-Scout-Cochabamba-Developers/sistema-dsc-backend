using DSC.Application.Authorization;
using DSC.Domain.Enums;
using DSC.Domain.Repositories;
using Microsoft.Extensions.DependencyInjection;

namespace DSC.Application.Files;

/// <summary>Propósitos de los archivos de un envío: solo entran por el envío, nunca por la subida suelta.</summary>
public static class SubmissionFiles
{
    public static readonly IReadOnlyList<SubmissionFileKind> Kinds =
    [
        SubmissionFileKind.Booklet,
        SubmissionFileKind.ProgramCycle,
        SubmissionFileKind.Attachment,
    ];

    public static string PurposeCodeOf(SubmissionFileKind kind) => $"SUBMISSION_{kind.ToCode()}";

    public static string LabelOf(SubmissionFileKind kind) =>
        kind switch
        {
            SubmissionFileKind.Booklet => "Cuadernillo en PDF",
            SubmissionFileKind.ProgramCycle => "Ciclo de programa en Excel",
            _ => "Anexo en PDF o Word",
        };

    public static FilePurpose PurposeOf(SubmissionFileKind kind, IServiceScopeFactory scopes) =>
        new(
            PurposeCodeOf(kind),
            kind switch
            {
                SubmissionFileKind.Booklet => [FileTypes.Pdf],
                SubmissionFileKind.ProgramCycle => [FileTypes.Excel],
                _ => [FileTypes.Pdf, FileTypes.Word],
            },
            new AccessRule(scopes),
            allowsDirectUpload: false
        );

    /// <summary>
    /// Lee el archivo quien puede leer el cuadernillo. El propósito es singleton, por eso los servicios se
    /// resuelven en un scope propio.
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
            var booklet = await scope
                .ServiceProvider.GetRequiredService<IBookletRepository>()
                .FindBySubmissionFileAsync(file.Id, cancellationToken);
            return booklet is not null
                && scope.ServiceProvider.GetRequiredService<BookletAccess>().CanRead(booklet);
        }
    }
}
