using DSC.Application.DTOs;

namespace DSC.Application.Interfaces;

/// <summary>Historial completo de asignaciones de revisor de un cuadernillo, con sus cambios y actores.</summary>
public interface IBookletReviewAssignmentsQuery
{
    Task<IReadOnlyList<BookletReviewAssignmentDto>> ListByBookletAsync(
        long bookletId,
        CancellationToken cancellationToken = default
    );
}
