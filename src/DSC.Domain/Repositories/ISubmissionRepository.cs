using DSC.Domain.Entities;

namespace DSC.Domain.Repositories;

/// <summary>Consultas de envíos; el alta y la revisión se hacen a través del cuadernillo bloqueado.</summary>
public interface ISubmissionRepository
{
    /// <summary>Con sus archivos y su revisión. Solo lectura.</summary>
    Task<Submission?> FindByIdAsync(long id, CancellationToken cancellationToken = default);

    /// <summary>Todas las versiones, por número y versión.</summary>
    Task<IReadOnlyList<Submission>> ListByBookletAsync(
        long bookletId,
        CancellationToken cancellationToken = default
    );

    /// <summary>Cuadernillo del envío, que nunca cambia, o nulo si no existe.</summary>
    Task<long?> FindBookletIdAsync(long id, CancellationToken cancellationToken = default);

    /// <summary>Completa con sus archivos un envío del cuadernillo ya cargado para modificarlo.</summary>
    Task LoadFilesAsync(Submission submission, CancellationToken cancellationToken = default);

    /// <summary>Completa con su cotejo y sus módulos un envío del cuadernillo ya cargado para modificarlo.</summary>
    Task LoadModuleCheckAsync(Submission submission, CancellationToken cancellationToken = default);

    /// <summary>
    /// Cuadernillos sin cerrar con un envío en revisión hecho antes de la hora indicada, por id. Sin bloquear:
    /// quien los procese debe bloquear cada uno y volver a comprobarlo.
    /// </summary>
    Task<IReadOnlyList<long>> ListBookletIdsUnderReviewSinceBeforeAsync(
        DateTime submittedBeforeUtc,
        CancellationToken cancellationToken = default
    );
}
