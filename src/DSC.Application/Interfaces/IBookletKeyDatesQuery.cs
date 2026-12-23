using DSC.Domain.Entities;
using DSC.Domain.Services;

namespace DSC.Application.Interfaces;

/// <param name="AdvisorPersonId">Asesor con vínculo aceptado, o null si no tiene.</param>
/// <param name="SecondSubmissionMade">Existe un envío número 2, en cualquier versión y estado.</param>
/// <param name="ThirdSubmissionMade">Existe un envío número 3, en cualquier versión y estado.</param>
public sealed record BookletKeyDates(
    long BookletId,
    Person Leader,
    string LevelCode,
    long? AdvisorPersonId,
    KeyDates Dates,
    bool SecondSubmissionMade,
    bool ThirdSubmissionMade
);

public interface IBookletKeyDatesQuery
{
    /// <summary>
    /// Cuadernillos sin cerrar con alguna fecha clave pendiente entre <paramref name="from"/> y
    /// <paramref name="to"/>, ambas incluidas. El límite de un envío ya hecho no está pendiente.
    /// </summary>
    Task<IReadOnlyList<BookletKeyDates>> ListWithPendingDatesAsync(
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken = default
    );
}
