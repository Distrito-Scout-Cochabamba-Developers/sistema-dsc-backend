using System.Linq.Expressions;
using DSC.Domain.Entities;
using DSC.Domain.Exceptions;
using DSC.Domain.Repositories;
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
            .Include(x => x.Session.Schedules)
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
        var query = WithProgramming()
            .Include(x => x.Session.Schedules)
            .AsNoTrackingWithIdentityResolution();
        if (from is { } start)
            query = query.Where(x => x.SessionDate >= start);
        if (to is { } end)
            query = query.Where(x => x.SessionDate <= end);
        if (instructorPersonId is { } personId)
            query = query.Where(InstructedBy(personId));
        return await query.AsSplitQuery().ToListAsync(cancellationToken);
    }

    public Task<bool> HasInstructedSchedulesAsync(
        long instructorPersonId,
        CancellationToken cancellationToken
    ) =>
        dbContext.TrainingModuleSchedules.AnyAsync(
            InstructedBy(instructorPersonId),
            cancellationToken
        );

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

    public Task<AttendanceList?> FindForCorrectionAsync(
        long scheduleId,
        CancellationToken cancellationToken
    ) =>
        dbContext
            .AttendanceLists.Include(x => x.Entries)
            .SingleOrDefaultAsync(x => x.TrainingModuleScheduleId == scheduleId, cancellationToken);

    public void AddCorrections(IEnumerable<AttendanceCorrection> corrections) =>
        dbContext.AttendanceCorrections.AddRange(corrections);

    public Task<TrainingModuleSession?> FindProgrammingForEvaluationAsync(
        long programmingId,
        CancellationToken cancellationToken
    ) =>
        dbContext
            .TrainingModuleSessions.Include(x => x.Status)
            .Include(x => x.Enrollments)
            .Include(x => x.Schedules)
                .ThenInclude(x => x.AttendanceList!.Entries)
            .AsNoTracking()
            .AsSplitQuery()
            .FirstOrDefaultAsync(x => x.Id == programmingId, cancellationToken);

    public async Task<IReadOnlyList<ModuleApproval>> ListApprovalsAsync(
        long programmingId,
        CancellationToken cancellationToken
    ) =>
        await dbContext
            .ModuleApprovals.Where(x => x.Enrollment.TrainingModuleSessionId == programmingId)
            .ToListAsync(cancellationToken);

    public void AddApproval(ModuleApproval approval) => dbContext.ModuleApprovals.Add(approval);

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

    private static Expression<Func<TrainingModuleSchedule, bool>> InstructedBy(long personId) =>
        x => x.Instructor != null && x.Instructor.PersonId == personId;

    private IQueryable<TrainingModuleSchedule> WithProgramming() =>
        dbContext
            .TrainingModuleSchedules.Include(x => x.Instructor)
            .Include(x => x.Session.Status)
            .Include(x => x.Session.TrainingModule);
}
