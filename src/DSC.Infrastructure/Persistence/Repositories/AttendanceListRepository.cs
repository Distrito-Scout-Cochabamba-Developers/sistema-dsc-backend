using DSC.Domain.Entities;
using DSC.Domain.Enums;
using DSC.Domain.Exceptions;
using DSC.Domain.Repositories;
using DSC.Domain.Services;
using DSC.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DSC.Infrastructure.Persistence.Repositories;

public class AttendanceListRepository(ScoutDbContext dbContext) : IAttendanceListRepository
{
    public async Task LockProgrammingForScheduleAsync(
        long scheduleId,
        CancellationToken cancellationToken
    )
    {
        await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT s.id FROM training_module_session s JOIN training_module_schedule b ON b.training_module_session_id = s.id WHERE b.id = {scheduleId} FOR UPDATE OF s",
            cancellationToken
        );
    }

    public async Task<IReadOnlyList<AttendanceCorrection>> ListCorrectionsAsync(
        long scheduleId,
        CancellationToken cancellationToken
    ) =>
        await dbContext
            .AttendanceCorrections.Where(x =>
                x.AttendanceListEntry.AttendanceList.TrainingModuleScheduleId == scheduleId
            )
            .Include(x => x.AttendanceListEntry.Enrollment.Person)
            .Include(x => x.CorrectedByUser.Person)
            .OrderByDescending(x => x.CorrectedAt)
            .ThenByDescending(x => x.Id)
            .AsNoTracking()
            .ToListAsync(cancellationToken);

    public Task<TrainingModuleSchedule?> FindScheduleAsync(
        long scheduleId,
        CancellationToken cancellationToken
    ) =>
        WithProgramming()
            .Include(x => x.Session.Enrollments)
                .ThenInclude(x => x.Person)
            .AsSplitQuery()
            .FirstOrDefaultAsync(x => x.Id == scheduleId, cancellationToken);

    public Task<TrainingModuleSchedule?> FindScheduleForAccessAsync(
        long scheduleId,
        CancellationToken cancellationToken
    ) =>
        WithProgramming()
            .AsNoTracking()
            .AsSplitQuery()
            .FirstOrDefaultAsync(x => x.Id == scheduleId, cancellationToken);

    public Task<AttendanceList?> FindByScheduleAsync(
        long scheduleId,
        CancellationToken cancellationToken
    ) =>
        dbContext
            .AttendanceLists.Include(x => x.Entries)
            .Include(x => x.RecordedByUser)
                .ThenInclude(x => x.Person)
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.TrainingModuleScheduleId == scheduleId, cancellationToken);

    public async Task<IReadOnlyList<TrainingModuleSchedule>> ListSchedulesAsync(
        DateOnly? from,
        DateOnly? to,
        long? instructorPersonId,
        CancellationToken cancellationToken
    )
    {
        var query = WithProgramming().AsNoTracking();
        if (from is { } start)
            query = query.Where(x => x.SessionDate >= start);
        if (to is { } end)
            query = query.Where(x => x.SessionDate <= end);
        if (instructorPersonId is { } personId)
            query = query.Where(x => x.Instructor != null && x.Instructor.PersonId == personId);
        return await query.AsSplitQuery().ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlySet<long>> ListRecordedScheduleIdsAsync(
        IReadOnlyCollection<long> scheduleIds,
        CancellationToken cancellationToken
    ) =>
        (
            await dbContext
                .AttendanceLists.Where(x => scheduleIds.Contains(x.TrainingModuleScheduleId))
                .Select(x => x.TrainingModuleScheduleId)
                .ToListAsync(cancellationToken)
        ).ToHashSet();

    public void Add(AttendanceList list) => dbContext.AttendanceLists.Add(list);

    public async Task CorrectAsync(
        long programmingId,
        long scheduleId,
        IReadOnlyList<(long EnrollmentId, bool Present)> entries,
        string? reason,
        long userId,
        DateTime correctedAt,
        CancellationToken cancellationToken
    )
    {
        await dbContext
            .Database.CreateExecutionStrategy()
            .ExecuteAsync(async () =>
            {
                await using var transaction = await dbContext.Database.BeginTransactionAsync(
                    cancellationToken
                );
                await dbContext.Database.ExecuteSqlInterpolatedAsync(
                    $"SELECT pg_advisory_xact_lock({programmingId})",
                    cancellationToken
                );
                var list =
                    await dbContext
                        .AttendanceLists.Include(x => x.Entries)
                        .SingleOrDefaultAsync(
                            x => x.TrainingModuleScheduleId == scheduleId,
                            cancellationToken
                        )
                    ?? throw new AttendanceNotRecordedException();
                var byEnrollment = list.Entries.ToDictionary(x => x.TrainingModuleEnrollmentId);
                if (entries.Any(x => !byEnrollment.ContainsKey(x.EnrollmentId)))
                    throw new InvalidAttendanceEntriesException(
                        "La inscripción no pertenece a la lista."
                    );
                var changed = entries
                    .Where(x => byEnrollment[x.EnrollmentId].Present != x.Present)
                    .ToList();
                if (changed.Count == 0)
                    throw new NoAttendanceChangesException();
                foreach (var entry in changed)
                {
                    var existing = byEnrollment[entry.EnrollmentId];
                    dbContext.AttendanceCorrections.Add(
                        new AttendanceCorrection
                        {
                            AttendanceListEntryId = existing.Id,
                            PreviousPresent = existing.Present,
                            NewPresent = entry.Present,
                            CorrectedByUserId = userId,
                            CorrectedAt = correctedAt,
                            Reason = reason,
                        }
                    );
                    existing.Present = entry.Present;
                }
                await dbContext.SaveChangesAsync(cancellationToken);
                await RecalculateApprovalsAsync(programmingId, correctedAt, cancellationToken);
                await dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            });
    }

    public async Task SaveAndRecalculateAsync(
        long programmingId,
        DateTime evaluatedAt,
        CancellationToken cancellationToken
    )
    {
        if (dbContext.Database.CurrentTransaction is not null)
        {
            await dbContext.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT pg_advisory_xact_lock({programmingId})",
                cancellationToken
            );
            await SaveChangesAsync(cancellationToken);
            await RecalculateApprovalsAsync(programmingId, evaluatedAt, cancellationToken);
            await dbContext.SaveChangesAsync(cancellationToken);
            return;
        }
        await dbContext
            .Database.CreateExecutionStrategy()
            .ExecuteAsync(async () =>
            {
                await using var transaction = await dbContext.Database.BeginTransactionAsync(
                    cancellationToken
                );
                await dbContext.Database.ExecuteSqlInterpolatedAsync(
                    $"SELECT pg_advisory_xact_lock({programmingId})",
                    cancellationToken
                );
                await SaveChangesAsync(cancellationToken);
                await RecalculateApprovalsAsync(programmingId, evaluatedAt, cancellationToken);
                await dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            });
    }

    public async Task RecalculateApprovalsAsync(
        long programmingId,
        DateTime evaluatedAt,
        CancellationToken cancellationToken
    )
    {
        var schedules = await dbContext
            .TrainingModuleSchedules.Where(s =>
                s.TrainingModuleSessionId == programmingId
                && s.Session.Status.Code.ToUpper() != "CANCELLED"
            )
            .OrderBy(s => s.SessionDate)
            .ThenBy(s => s.EndTime)
            .ThenBy(s => s.Id)
            .Select(s => new
            {
                s.Id,
                s.SessionDate,
                Cancelled = s.Status == TrainingSessionStatus.Cancelled,
            })
            .ToListAsync(cancellationToken);
        // La última sesión no cancelada cierra la programación: con su lista se evalúan los módulos.
        if (schedules.LastOrDefault(s => !s.Cancelled) is not { } last)
            return;
        var ids = schedules.Select(s => s.Id).ToArray();
        var lists = await dbContext
            .AttendanceLists.Where(l => ids.Contains(l.TrainingModuleScheduleId))
            .Include(l => l.Entries)
            .ToListAsync(cancellationToken);
        if (!lists.Any(l => l.TrainingModuleScheduleId == last.Id))
            return;
        var enrollments = await dbContext
            .TrainingModuleEnrollments.Where(e => e.TrainingModuleSessionId == programmingId)
            .Select(e => e.Id)
            .ToListAsync(cancellationToken);
        var approvals = await dbContext
            .ModuleApprovals.Where(a => enrollments.Contains(a.TrainingModuleEnrollmentId))
            .ToDictionaryAsync(a => a.TrainingModuleEnrollmentId, cancellationToken);
        foreach (var enrollmentId in enrollments)
        {
            var result = ModuleApprovalEvaluator.Evaluate(
                schedules.Select(s => new SessionAttendance(
                    s.SessionDate,
                    s.Cancelled,
                    lists
                        .FirstOrDefault(l => l.TrainingModuleScheduleId == s.Id)
                        ?.Entries.FirstOrDefault(e => e.TrainingModuleEnrollmentId == enrollmentId)
                        ?.Present
                ))
            )!;
            if (!approvals.TryGetValue(enrollmentId, out var approval))
            {
                approval = new ModuleApproval { TrainingModuleEnrollmentId = enrollmentId };
                dbContext.ModuleApprovals.Add(approval);
            }
            approval.Approved = result.Approved;
            approval.ApprovalDate = result.ApprovalDate;
            approval.EvaluatedAt = evaluatedAt;
        }
    }

    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex)
            when (ex.InnerException
                    is PostgresException
                    {
                        SqlState: PostgresErrorCodes.UniqueViolation,
                        ConstraintName: AttendanceListConfiguration.ScheduleIndex
                    }
            )
        {
            dbContext.ChangeTracker.Clear();
            throw new AttendanceAlreadyRecordedException();
        }
    }

    private IQueryable<TrainingModuleSchedule> WithProgramming() =>
        dbContext
            .TrainingModuleSchedules.Include(x => x.Instructor)
            .Include(x => x.Session.Status)
            .Include(x => x.Session.TrainingModule);
}
