using DSC.Application.DTOs;
using DSC.Application.Interfaces;
using DSC.Domain.Entities;
using DSC.Domain.Enums;
using DSC.Domain.Services;
using DSC.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace DSC.Infrastructure;

public sealed class TrainingHistoryReadModel(ScoutDbContext db) : ITrainingHistoryReadModel
{
    public async Task<TrainingHistoryLeaderDto?> FindLeaderAsync(
        long personId,
        CancellationToken cancellationToken = default
    )
    {
        var person = await db
            .ScoutLeaders.AsNoTracking()
            .Where(leader => leader.PersonId == personId)
            .Select(leader => leader.Person)
            .FirstOrDefaultAsync(cancellationToken);
        return person is null
            ? null
            : new TrainingHistoryLeaderDto(person.Id, person.FullName, person.IdCard);
    }

    public async Task<IReadOnlyList<RoverProgrammingDto>> ListRoverProgrammingsAsync(
        long personId,
        CancellationToken cancellationToken
    ) =>
        await db
            .TrainingModuleEnrollments.AsNoTracking()
            .Where(e =>
                e.PersonId == personId
                && e.FormationCondition == FormationConditionCodes.Rover
                && !e.HadAccount
            )
            .OrderByDescending(e => e.CreatedAt)
            .ThenByDescending(e => e.Id)
            .Select(e => new RoverProgrammingDto(
                e.TrainingModuleSessionId,
                e.Session.TrainingModule.Name,
                e.Session.Schedules.Where(s => s.Status != TrainingSessionStatus.Cancelled)
                    .OrderBy(s => s.PartNumber)
                    .Select(s => new RoverAttendanceDto(
                        s.PartNumber,
                        s.SessionDate,
                        s.AttendanceList!.Entries.Where(entry =>
                                entry.TrainingModuleEnrollmentId == e.Id
                            )
                            .Select(entry => (bool?)entry.Present)
                            .FirstOrDefault()
                    ))
                    .ToList()
            ))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<TrainingHistoryModuleRow>> ListModulesAsync(
        long personId,
        CancellationToken cancellationToken = default
    )
    {
        var approvals = await db
            .ModuleApprovals.AsNoTracking()
            .Where(approval => approval.Enrollment.PersonId == personId)
            .Select(approval => new
            {
                ModuleId = approval.Enrollment.Session.TrainingModuleId,
                ApprovalDate = approval.Approved ? approval.ApprovalDate : null,
            })
            .ToListAsync(cancellationToken);
        var records = await db
            .PriorModuleRecords.AsNoTracking()
            .Where(record => record.PersonId == personId)
            .Select(record => new
            {
                ModuleId = record.TrainingModuleId,
                record.ApprovalDate,
                record.CertificateFileId,
                Registrar = record.RegisteredByUser.Person,
            })
            .ToListAsync(cancellationToken);

        var moduleIds = approvals
            .Select(a => a.ModuleId)
            .Concat(records.Select(r => r.ModuleId))
            .Distinct()
            .ToArray();
        var catalog = await LoadCatalogAsync(moduleIds, cancellationToken);

        return
        [
            .. approvals.Select(approval =>
                Row(catalog[approval.ModuleId], approval.ApprovalDate, null, null)
            ),
            .. records.Select(record =>
                Row(
                    catalog[record.ModuleId],
                    record.ApprovalDate,
                    PersonRefDto.From(record.Registrar),
                    record.CertificateFileId
                )
            ),
        ];
    }

    public async Task<IReadOnlyList<TaughtSession>> ListTaughtSessionsAsync(
        long personId,
        CancellationToken cancellationToken = default
    ) =>
        await db
            .TrainingModuleSchedules.AsNoTracking()
            .Where(schedule =>
                schedule.Instructor != null
                && schedule.Instructor.PersonId == personId
                && schedule.Status != TrainingSessionStatus.Cancelled
                && schedule.Session.Status.Code != "CANCELLED"
            )
            .Select(schedule => new TaughtSession(
                schedule.Session.TrainingModuleId,
                schedule.Session.TrainingModule.Name,
                schedule.SessionDate
            ))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<UsedOrReservedModule>> ListUsedOrReservedModulesAsync(
        long personId,
        CancellationToken cancellationToken = default
    )
    {
        // Las reservas se leen antes que los usos: una confirmación simultánea convierte unas en otros.
        var reserved = await db
            .Submissions.AsNoTracking()
            .Where(x =>
                x.Booklet.LeaderPersonId == personId
                && x.Booklet.Status != BookletStatus.LevelConfirmed
                && x.Booklet.Status != BookletStatus.NotApproved
                && x.Number == SubmissionSlot.LastNumber
                && !x.Booklet.Submissions.Any(later =>
                    later.Number == x.Number && later.Version > x.Version
                )
            )
            .SelectMany(
                x => x.ModuleCheck!.Modules.Where(module => !module.Mandatory),
                (x, module) =>
                    new
                    {
                        module.TrainingModuleId,
                        x.Booklet.TrainingLevelId,
                        x.Booklet.TrainingLevel.Code,
                    }
            )
            .ToListAsync(cancellationToken);
        // Un nivel que ya estaba vigente conserva su fecha de obtención: la de confirmación es la del cierre.
        var used = await db
            .VoluntaryModuleUses.AsNoTracking()
            .Where(use =>
                use.Confirmation.PersonId == personId
                && use.Confirmation.GrantedLevel.WithdrawnAt == null
            )
            .Select(use => new
            {
                use.TrainingModuleId,
                use.Confirmation.TrainingLevelId,
                use.Confirmation.GrantedLevel.TrainingLevel.Code,
                ConfirmedAt = use.Confirmation.Booklet.ClosedAt!.Value,
            })
            .ToListAsync(cancellationToken);

        return
        [
            .. reserved.Select(x => new UsedOrReservedModule(
                x.TrainingModuleId,
                x.TrainingLevelId,
                x.Code,
                ConfirmedOn: null
            )),
            .. used.Select(x => new UsedOrReservedModule(
                x.TrainingModuleId,
                x.TrainingLevelId,
                x.Code,
                x.ConfirmedAt.ToBoliviaDate()
            )),
        ];
    }

    public async Task<IReadOnlyList<MandatoryModuleUse>> ListMandatoryModuleUsesAsync(
        long personId,
        CancellationToken cancellationToken = default
    )
    {
        var uses = await db
            .LevelConfirmations.AsNoTracking()
            .Where(confirmation =>
                confirmation.PersonId == personId && confirmation.GrantedLevel.WithdrawnAt == null
            )
            .SelectMany(
                confirmation =>
                    confirmation.Submission.ModuleCheck!.Modules.Where(module => module.Mandatory),
                (confirmation, module) =>
                    new
                    {
                        module.TrainingModuleId,
                        confirmation.GrantedLevel.TrainingLevel.Code,
                        ConfirmedAt = confirmation.Booklet.ClosedAt!.Value,
                    }
            )
            .ToListAsync(cancellationToken);
        return
        [
            .. uses.Select(use => new MandatoryModuleUse(
                use.TrainingModuleId,
                use.Code,
                use.ConfirmedAt.ToBoliviaDate()
            )),
        ];
    }

    private sealed record ModuleInfo(
        long Id,
        string Name,
        string[] LineCodes,
        string[] MandatoryForLevelCodes
    );

    private async Task<Dictionary<long, ModuleInfo>> LoadCatalogAsync(
        long[] moduleIds,
        CancellationToken cancellationToken
    )
    {
        var modules = await db
            .TrainingModules.AsNoTracking()
            .Where(module => moduleIds.Contains(module.Id))
            .Select(module => new
            {
                module.Id,
                module.Name,
                Lines = module
                    .ModuleLines.Select(line => new { line.TrainingLineId, line.TrainingLine.Code })
                    .ToList(),
            })
            .ToListAsync(cancellationToken);
        var mandatory = await db
            .TrainingLevelMandatoryModules.AsNoTracking()
            .Where(link => moduleIds.Contains(link.TrainingModuleId))
            .Select(link => new
            {
                link.TrainingModuleId,
                link.TrainingLevelRequirement.TrainingLevel.TrainingLineId,
                link.TrainingLevelRequirement.TrainingLevel.Code,
            })
            .ToListAsync(cancellationToken);

        return modules.ToDictionary(
            module => module.Id,
            module =>
            {
                var lineIds = module.Lines.Select(line => line.TrainingLineId).ToHashSet();
                return new ModuleInfo(
                    module.Id,
                    module.Name,
                    [.. module.Lines.Select(line => line.Code).Order(StringComparer.Ordinal)],
                    [
                        .. mandatory
                            .Where(link =>
                                link.TrainingModuleId == module.Id
                                && lineIds.Contains(link.TrainingLineId)
                            )
                            .Select(link => link.Code)
                            .Distinct()
                            .Order(StringComparer.Ordinal),
                    ]
                );
            }
        );
    }

    private static TrainingHistoryModuleRow Row(
        ModuleInfo module,
        DateOnly? approvalDate,
        PersonRefDto? registeredBy,
        long? certificateFileId
    ) =>
        new(
            module.Id,
            module.Name,
            module.LineCodes,
            module.MandatoryForLevelCodes,
            approvalDate,
            registeredBy,
            certificateFileId
        );
}
