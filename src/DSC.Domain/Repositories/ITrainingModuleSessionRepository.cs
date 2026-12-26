using DSC.Domain.Entities;

namespace DSC.Domain.Repositories;

/// <summary>
/// Datos mínimos de una inscripción compartida por autoservicio y Secretaría.
/// El origen y el operador los decide el canal; la operación no crea un
/// contador aparte: usa el cupo de <see cref="TrainingModuleSession"/>.
/// </summary>
public record SessionEnrollmentRequest(
    long SessionId,
    long PersonId,
    string EnrollmentSourceCode,
    string EnrollmentSourceName,
    long? RegisteredByUserId
);

public interface ITrainingModuleSessionRepository
{
    Task LockProgrammingAsync(long id, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;
    Task<IReadOnlyList<TrainingModuleSession>> ListForCalendarAsync(
        DateOnly? from,
        DateOnly? to,
        CancellationToken cancellationToken = default
    );

    Task<IReadOnlyList<TrainingModuleSession>> ListForAdminAsync(
        long? moduleId,
        CancellationToken cancellationToken = default
    );

    Task<TrainingModuleSession?> GetByIdForCalendarAsync(
        long id,
        CancellationToken cancellationToken = default
    );

    Task<TrainingModuleSession?> GetByIdForEditAsync(
        long id,
        CancellationToken cancellationToken = default
    );

    Task<TrainingModuleSessionStatus?> GetStatusByCodeAsync(
        string code,
        CancellationToken cancellationToken = default
    );

    Task<TrainingModuleSessionStatus> GetOrCreateStatusByCodeAsync(
        string code,
        string name,
        CancellationToken cancellationToken = default
    );

    Task<EnrollmentSource?> GetEnrollmentSourceByCodeAsync(
        string code,
        CancellationToken cancellationToken = default
    );

    Task<EnrollmentSource> GetOrCreateEnrollmentSourceByCodeAsync(
        string code,
        string name,
        CancellationToken cancellationToken = default
    );

    Task<Facility?> GetFacilityByIdAsync(long id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Busca usuarios con cuenta activa (y persona asociada) aptos como disertante interno.
    /// </summary>
    Task<IReadOnlyList<User>> SearchActiveInstructorCandidatesAsync(
        string? search,
        int limit,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Obtiene un usuario por <paramref name="userId"/> o <paramref name="personId"/> con estado y persona cargados.
    /// </summary>
    Task<User?> GetInstructorCandidateUserAsync(
        long? userId,
        long? personId,
        CancellationToken cancellationToken = default
    );

    Task AddSessionAsync(
        TrainingModuleSession session,
        CancellationToken cancellationToken = default
    );

    void RemoveSchedule(TrainingModuleSchedule schedule);

    Task<bool> HasRecordedAttendanceAsync(long sessionId, CancellationToken cancellationToken);

    void RemoveInstructor(TrainingModuleInstructor instructor);

    Task SaveChangesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Inscribe a una persona validando ventana, duplicado y cupo en una sola
    /// operación. En PostgreSQL requiere una transacción ambiente (la abre
    /// <c>IUnitOfWork</c>) de nivel READ COMMITTED y bloquea la fila de la
    /// programación para serializar competidores por el último cupo.
    /// </summary>
    Task<TrainingModuleEnrollment> EnrollAsync(
        SessionEnrollmentRequest request,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Elimina la inscripción de la persona si aún puede cancelarse. Exige la misma transacción que
    /// <see cref="EnrollAsync"/> y toma los mismos bloqueos. La invitación de cuenta que nació con la
    /// inscripción se conserva sin ella.
    /// </summary>
    Task CancelEnrollmentAsync(
        long sessionId,
        long personId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Elimina inscripciones de una programación ya bloqueada. Conserva sus invitaciones de cuenta y cierra
    /// las que seguían sin entregar.
    /// </summary>
    Task RemoveEnrollmentsAsync(
        IReadOnlyCollection<long> enrollmentIds,
        CancellationToken cancellationToken = default
    );
}
