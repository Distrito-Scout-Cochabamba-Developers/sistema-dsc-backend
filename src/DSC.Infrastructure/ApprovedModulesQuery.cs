using DSC.Application.Interfaces;
using DSC.Domain.Entities;
using DSC.Domain.Enums;
using DSC.Domain.Services;
using DSC.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace DSC.Infrastructure;

public sealed class ApprovedModulesQuery(ScoutDbContext db, ITrainingHistoryReadModel history)
    : IApprovedModulesQuery
{
    public async Task<IReadOnlyList<ApprovedModule>> ListAsync(
        long personId,
        CancellationToken cancellationToken = default
    )
    {
        var rows = await history.ListModulesAsync(personId, cancellationToken);
        var lineIds = await db
            .TrainingLines.AsNoTracking()
            .ToDictionaryAsync(x => x.Code, x => x.Id, cancellationToken);
        var used = await db
            .VoluntaryModuleUses.Where(x =>
                x.Confirmation.PersonId == personId
                && x.Confirmation.GrantedLevel.WithdrawnAt == null
            )
            .Select(x => new { x.TrainingModuleId, x.Confirmation.TrainingLevelId })
            .ToListAsync(cancellationToken);
        var reserved = await db
            .Submissions.Where(x =>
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
                (x, module) => new { module.TrainingModuleId, x.Booklet.TrainingLevelId }
            )
            .ToListAsync(cancellationToken);
        var levels = used.Concat(reserved)
            .ToLookup(x => x.TrainingModuleId, x => x.TrainingLevelId);

        return
        [
            .. from row in rows
            where row.Approved
            select new ApprovedModule(
                row.ModuleId,
                row.ModuleName,
                row.ApprovalDate!.Value,
                [.. row.LineCodes.Select(code => lineIds[code])],
                [.. levels[row.ModuleId].Distinct()]
            ),
        ];
    }
}
