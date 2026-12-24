using DSC.Application.Interfaces;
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
        var levels = (await history.ListCommitmentsAsync(personId, cancellationToken)).ToLookup(
            x => x.ModuleId,
            x => x.LevelId
        );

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
