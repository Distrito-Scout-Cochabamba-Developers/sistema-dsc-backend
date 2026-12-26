using System.Data;
using DSC.Domain.Entities;
using DSC.Domain.Enums;
using DSC.Domain.Exceptions;
using DSC.Domain.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace DSC.Infrastructure.Persistence.Repositories;

public class TrainingModuleSessionRepository(
    ScoutDbContext dbContext,
    TimeProvider? timeProvider = null
) : ITrainingModuleSessionRepository
{
    public async Task LockProgrammingAsync(long id, CancellationToken cancellationToken = default)
    {
        if (dbContext.Database.IsRelational())
            await dbContext.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT 1 FROM training_module_session WHERE id = {id} FOR UPDATE",
                cancellationToken
            );
    }

    public async Task<IReadOnlyList<TrainingModuleSession>> ListForCalendarAsync(
        DateOnly? from,
        DateOnly? to,
        CancellationToken cancellationToken = default
    )
    {
        var query = CalendarQuery();

        if (from.HasValue || to.HasValue)
            query = query.Where(session =>
                session.Schedules.Any(block =>
                    (!from.HasValue || block.SessionDate >= from.Value)
                    && (!to.HasValue || block.SessionDate <= to.Value)
                    // Una cancelada solo cuenta si no queda ninguna otra, como en las fechas publicadas.
                    && (
                        block.Status != TrainingSessionStatus.Cancelled
                        || session.Schedules.All(other =>
                            other.Status == TrainingSessionStatus.Cancelled
                        )
                    )
                )
            );

        return await query.OrderBy(session => session.Id).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<TrainingModuleSession>> ListForAdminAsync(
        long? moduleId,
        CancellationToken cancellationToken = default
    )
    {
        var query = CalendarQuery();
        if (moduleId.HasValue)
            query = query.Where(session => session.TrainingModuleId == moduleId.Value);

        return await query.OrderBy(session => session.Id).ToListAsync(cancellationToken);
    }

    public Task<TrainingModuleSession?> GetByIdForCalendarAsync(
        long id,
        CancellationToken cancellationToken = default
    ) => CalendarQuery().FirstOrDefaultAsync(session => session.Id == id, cancellationToken);

    public Task<TrainingModuleSession?> GetByIdForEditAsync(
        long id,
        CancellationToken cancellationToken = default
    ) =>
        dbContext
            .TrainingModuleSessions.Include(session => session.Status)
            .Include(session => session.TrainingModule)
            .Include(session => session.Schedules)
                .ThenInclude(block => block.Facility)
            .Include(session => session.Schedules)
                .ThenInclude(block => block.Instructor!.Evaluations)
            .Include(session => session.Schedules)
                .ThenInclude(block => block.AttendanceList)
            .Include(session => session.Enrollments)
            .FirstOrDefaultAsync(session => session.Id == id, cancellationToken);

    public Task<TrainingModuleSessionStatus?> GetStatusByCodeAsync(
        string code,
        CancellationToken cancellationToken = default
    )
    {
        var normalized = code.Trim();
        return dbContext
            .TrainingModuleSessionStatuses.AsNoTracking()
            .FirstOrDefaultAsync(
                status => status.Code.ToLower() == normalized.ToLower(),
                cancellationToken
            );
    }

    public async Task<TrainingModuleSessionStatus> GetOrCreateStatusByCodeAsync(
        string code,
        string name,
        CancellationToken cancellationToken = default
    )
    {
        var normalized = code.Trim();
        var existing = await dbContext.TrainingModuleSessionStatuses.FirstOrDefaultAsync(
            status => status.Code.ToLower() == normalized.ToLower(),
            cancellationToken
        );
        if (existing is not null)
            return existing;

        var created = new TrainingModuleSessionStatus
        {
            Code = normalized.ToUpperInvariant(),
            Name = name,
            Description = name,
        };
        dbContext.TrainingModuleSessionStatuses.Add(created);
        await dbContext.SaveChangesAsync(cancellationToken);
        return created;
    }

    public Task<EnrollmentSource?> GetEnrollmentSourceByCodeAsync(
        string code,
        CancellationToken cancellationToken = default
    )
    {
        var normalized = code.Trim();
        return dbContext
            .EnrollmentSources.AsNoTracking()
            .FirstOrDefaultAsync(
                source => source.Code.ToLower() == normalized.ToLower(),
                cancellationToken
            );
    }

    public async Task<EnrollmentSource> GetOrCreateEnrollmentSourceByCodeAsync(
        string code,
        string name,
        CancellationToken cancellationToken = default
    )
    {
        var normalized = code.Trim();
        var existing = await dbContext.EnrollmentSources.FirstOrDefaultAsync(
            source => source.Code.ToLower() == normalized.ToLower(),
            cancellationToken
        );
        if (existing is not null)
            return existing;

        var created = new EnrollmentSource
        {
            Code = normalized.ToUpperInvariant(),
            Name = name,
            Description = name,
        };
        dbContext.EnrollmentSources.Add(created);
        await dbContext.SaveChangesAsync(cancellationToken);
        return created;
    }

    public Task<Facility?> GetFacilityByIdAsync(
        long id,
        CancellationToken cancellationToken = default
    ) =>
        dbContext
            .Facilities.AsNoTracking()
            .FirstOrDefaultAsync(facility => facility.Id == id, cancellationToken);

    public async Task<IReadOnlyList<User>> SearchActiveInstructorCandidatesAsync(
        string? search,
        int limit,
        CancellationToken cancellationToken = default
    )
    {
        var query = dbContext
            .Users.AsNoTracking()
            .Include(user => user.UserStatus)
            .Include(user => user.Person)
            .Include(user => user.UserRoles)
                .ThenInclude(userRole => userRole.Role)
            .Where(user =>
                user.UserStatus != null
                && user.UserStatus.Code.ToUpper() == "ACTIVE"
                && user.Person != null
                && (
                    user.Person.FormationCondition == null
                    || user.Person.FormationCondition != FormationConditionCodes.Rover
                )
            );

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            query = query.Where(user =>
                user.Username.ToLower().Contains(term)
                || user.Email.ToLower().Contains(term)
                || user.Person.IdCard.ToLower().Contains(term)
                || user.Person.FirstName.ToLower().Contains(term)
                || (
                    user.Person.MiddleName != null
                    && user.Person.MiddleName.ToLower().Contains(term)
                )
                || user.Person.FirstLastName.ToLower().Contains(term)
                || (
                    user.Person.SecondLastName != null
                    && user.Person.SecondLastName.ToLower().Contains(term)
                )
                || (
                    user.Person.FirstName
                    + " "
                    + (user.Person.MiddleName != null ? user.Person.MiddleName + " " : "")
                    + user.Person.FirstLastName
                    + (user.Person.SecondLastName != null ? " " + user.Person.SecondLastName : "")
                )
                    .ToLower()
                    .Contains(term)
            );
        }

        return await query
            .OrderBy(user => user.Person.FirstName)
            .ThenBy(user => user.Person.FirstLastName)
            .ThenBy(user => user.Id)
            .Take(limit)
            .ToListAsync(cancellationToken);
    }

    public Task<User?> GetInstructorCandidateUserAsync(
        long? userId,
        long? personId,
        CancellationToken cancellationToken = default
    )
    {
        var query = dbContext
            .Users.AsNoTracking()
            .Include(user => user.UserStatus)
            .Include(user => user.Person);

        if (userId.HasValue)
            return query.FirstOrDefaultAsync(user => user.Id == userId.Value, cancellationToken);

        if (personId.HasValue)
            return query.FirstOrDefaultAsync(
                user => user.PersonId == personId.Value,
                cancellationToken
            );

        return Task.FromResult<User?>(null);
    }

    public async Task AddSessionAsync(
        TrainingModuleSession session,
        CancellationToken cancellationToken = default
    )
    {
        await dbContext.TrainingModuleSessions.AddAsync(session, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public Task<bool> HasRecordedAttendanceAsync(
        long sessionId,
        CancellationToken cancellationToken
    ) =>
        dbContext.AttendanceLists.AnyAsync(
            list => list.TrainingModuleSessionId == sessionId,
            cancellationToken
        );

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
        dbContext.SaveChangesAsync(cancellationToken);

    public async Task<TrainingModuleEnrollment> EnrollAsync(
        SessionEnrollmentRequest request,
        CancellationToken cancellationToken = default
    )
    {
        await LockForEnrollmentAsync(request.SessionId, request.PersonId, cancellationToken);
        var person =
            await dbContext
                .Persons.AsNoTracking()
                .SingleOrDefaultAsync(p => p.Id == request.PersonId, cancellationToken)
            ?? throw new KeyNotFoundException();
        if (
            request.EnrollmentSourceCode == "SECRETARIAT"
            && !FormationConditionCodes.IsKnown(person.FormationCondition)
        )
            throw new DomainException(
                "La condición de formación de la persona no está registrada."
            );

        var session =
            await GetByIdForCalendarAsync(request.SessionId, cancellationToken)
            ?? throw new KeyNotFoundException(
                $"No se encontró ninguna programación con el id '{request.SessionId}'."
            );

        // La hora se toma con la programación ya bloqueada: la espera no alarga la ventana.
        session.EnsureCanEnroll(
            request.PersonId,
            (timeProvider ?? TimeProvider.System).GetUtcNow()
        );

        var source = await GetOrCreateEnrollmentSourceByCodeAsync(
            request.EnrollmentSourceCode,
            request.EnrollmentSourceName,
            cancellationToken
        );

        var enrollment = new TrainingModuleEnrollment
        {
            TrainingModuleSessionId = session.Id,
            PersonId = request.PersonId,
            EnrollmentSourceId = source.Id,
            RegisteredByUserId = request.RegisteredByUserId,
            FormationCondition = person.FormationCondition,
            HadAccount = await dbContext.Users.AnyAsync(
                user => user.PersonId == person.Id,
                cancellationToken
            ),
        };

        dbContext.TrainingModuleEnrollments.Add(enrollment);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (IsDuplicateEnrollment(exception))
        {
            throw new AlreadyEnrolledException();
        }

        return enrollment;
    }

    public async Task CancelEnrollmentAsync(
        long sessionId,
        long personId,
        CancellationToken cancellationToken = default
    )
    {
        await LockForEnrollmentAsync(sessionId, personId, cancellationToken);
        var session =
            await GetByIdForCalendarAsync(sessionId, cancellationToken)
            ?? throw new KeyNotFoundException(
                $"No se encontró ninguna programación con el id '{sessionId}'."
            );

        var utcNow = (timeProvider ?? TimeProvider.System).GetUtcNow();
        var enrollment = session.EnsureCanCancelEnrollment(personId, utcNow);

        await RemoveEnrollmentsAsync([enrollment.Id], cancellationToken);
    }

    public async Task SaveEditAsync(
        ProgrammingEditEffects effects,
        CancellationToken cancellationToken = default
    )
    {
        dbContext.TrainingModuleInstructors.RemoveRange(
            effects
                .RemovedSchedules.Select(schedule => schedule.Instructor)
                .OfType<TrainingModuleInstructor>()
                .ToArray()
        );
        dbContext.TrainingModuleSchedules.RemoveRange(effects.RemovedSchedules);
        await dbContext.SaveChangesAsync(cancellationToken);

        if (effects.ReleasedEnrollments.Count > 0)
            await RemoveEnrollmentsAsync(
                [.. effects.ReleasedEnrollments.Select(enrollment => enrollment.Id)],
                cancellationToken
            );
    }

    private async Task RemoveEnrollmentsAsync(
        IReadOnlyCollection<long> enrollmentIds,
        CancellationToken cancellationToken
    )
    {
        var now = (timeProvider ?? TimeProvider.System).GetUtcNow().UtcDateTime;

        // Quien cancela o dicta ya tiene cuenta activa: una invitación sin entregar deja de tener sentido.
        await dbContext
            .AccountInvitations.Where(invitation =>
                invitation.EnrollmentId != null
                && enrollmentIds.Contains(invitation.EnrollmentId.Value)
                && invitation.Status == AccountInvitation.Pending
            )
            .ExecuteUpdateAsync(
                update =>
                    update
                        .SetProperty(invitation => invitation.Status, AccountInvitation.Closed)
                        .SetProperty(invitation => invitation.UpdatedAt, now),
                cancellationToken
            );
        await dbContext
            .TrainingModuleEnrollments.Where(item => enrollmentIds.Contains(item.Id))
            .ExecuteDeleteAsync(cancellationToken);
    }

    /// <summary>
    /// Bloquea la programación y luego a la persona. La fila de la programación es también la fuente del
    /// cupo: serializa a los competidores antes de leer el conteo.
    /// </summary>
    private async Task LockForEnrollmentAsync(
        long sessionId,
        long personId,
        CancellationToken cancellationToken
    )
    {
        if (!dbContext.Database.IsRelational())
            return;

        if (dbContext.Database.CurrentTransaction is null)
            throw new InvalidOperationException(
                "La inscripción atómica requiere una transacción ambiente."
            );

        if (
            dbContext.Database.CurrentTransaction.GetDbTransaction().IsolationLevel
            != IsolationLevel.ReadCommitted
        )
            throw new InvalidOperationException(
                "La inscripción atómica requiere una transacción READ COMMITTED."
            );

        await LockProgrammingAsync(sessionId, cancellationToken);
        await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT 1 FROM person WHERE id = {personId} FOR UPDATE",
            cancellationToken
        );
    }

    private static bool IsDuplicateEnrollment(DbUpdateException exception) =>
        exception.InnerException
            is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } postgres
        && postgres.ConstraintName
            == "IX_training_module_enrollment_training_module_session_id_perso~";

    private IQueryable<TrainingModuleSession> CalendarQuery() =>
        dbContext
            .TrainingModuleSessions.AsNoTracking()
            .Include(session => session.Status)
            .Include(session => session.TrainingModule)
                .ThenInclude(module => module.ModuleLines)
                    .ThenInclude(link => link.TrainingLine)
            .Include(session => session.TrainingModule)
                .ThenInclude(module => module.MandatoryForLevelRequirements)
                    .ThenInclude(link => link.TrainingLevelRequirement.TrainingLevel)
            .Include(session => session.Schedules)
                .ThenInclude(block => block.Facility)
            .Include(session => session.Schedules)
                .ThenInclude(block => block.Instructor!.Person)
            .Include(session => session.Schedules)
                .ThenInclude(block => block.AttendanceList)
            .Include(session => session.Schedules)
                .ThenInclude(block => block.CancelledByUser!.Person)
            .Include(session => session.Enrollments)
            .Where(session => session.Schedules.Any())
            .AsSplitQuery();
}
