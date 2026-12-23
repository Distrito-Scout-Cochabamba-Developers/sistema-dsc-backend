using DSC.Domain.Entities;
using DSC.Domain.Repositories;
using DSC.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace DSC.Infrastructure.Persistence.Repositories;

public class LeaderTrainingLevelRepository(ScoutDbContext dbContext)
    : ILeaderTrainingLevelRepository
{
    public async Task<IReadOnlyList<ScoutLeaderTrainingLevel>> ListByPersonAsync(
        long personId,
        CancellationToken cancellationToken
    ) =>
        await dbContext
            .ScoutLeaderTrainingLevels.AsNoTracking()
            .Where(x => x.PersonId == personId)
            .Include(x => x.TrainingLevel)
                .ThenInclude(level => level.TrainingLine)
            .Include(x => x.GrantedByUser)
                .ThenInclude(user => user.Person)
            .Include(x => x.WithdrawnByUser)
                .ThenInclude(user => user!.Person)
            .OrderBy(x => x.WithdrawnAt != null)
            .ThenByDescending(x => x.GrantedOn)
            .ThenBy(x => x.Id)
            .AsSplitQuery()
            .ToListAsync(cancellationToken);

    public Task<ScoutLeaderTrainingLevel?> FindCurrentAsync(
        long personId,
        TrainingLevelId levelId,
        CancellationToken cancellationToken
    ) =>
        dbContext.ScoutLeaderTrainingLevels.SingleOrDefaultAsync(
            x => x.PersonId == personId && x.TrainingLevelId == levelId && x.WithdrawnAt == null,
            cancellationToken
        );

    public async Task<IReadOnlyCollection<long>> ListUsedModuleIdsAsync(
        long grantedLevelId,
        CancellationToken cancellationToken
    ) =>
        await dbContext
            .VoluntaryModuleUses.Where(x => x.GrantedLevelId == grantedLevelId)
            .Select(x => x.TrainingModuleId)
            .ToListAsync(cancellationToken);

    public void Add(ScoutLeaderTrainingLevel level) =>
        dbContext.ScoutLeaderTrainingLevels.Add(level);

    public void AddUse(VoluntaryModuleUse use) => dbContext.VoluntaryModuleUses.Add(use);
}
