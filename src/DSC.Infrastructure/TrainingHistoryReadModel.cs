using DSC.Application.DTOs;
using DSC.Application.Interfaces;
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

    public async Task<IReadOnlyDictionary<long, VoluntaryModuleUseRow>> ListUsesAsync(
        long personId,
        CancellationToken cancellationToken = default
    )
    {
        // Un nivel que ya estaba vigente conserva su fecha de obtención: la de confirmación es la del cierre.
        var uses = await db
            .VoluntaryModuleUses.AsNoTracking()
            .Where(use => use.PersonId == personId && use.GrantedLevel.WithdrawnAt == null)
            .Select(use => new
            {
                use.TrainingModuleId,
                use.GrantedLevel.TrainingLevelId,
                use.GrantedLevel.TrainingLevel.Code,
                use.GrantedLevel.GrantedOn,
                ClosedAt = db
                    .Booklets.Where(booklet =>
                        booklet.LeaderPersonId == personId
                        && booklet.TrainingLevelId == use.GrantedLevel.TrainingLevelId
                        && booklet.Status == BookletStatus.LevelConfirmed
                    )
                    .Max(booklet => booklet.ClosedAt),
            })
            .ToListAsync(cancellationToken);
        return uses.GroupBy(use => use.TrainingModuleId)
            .ToDictionary(
                group => group.Key,
                group =>
                    group
                        .Select(use => new VoluntaryModuleUseRow(
                            use.TrainingLevelId,
                            use.Code,
                            use.ClosedAt?.ToBoliviaDate() ?? use.GrantedOn
                        ))
                        .MaxBy(use => use.ConfirmedOn)!
            );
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
