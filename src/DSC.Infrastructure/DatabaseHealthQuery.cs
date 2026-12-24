using DSC.Application.Interfaces;
using DSC.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace DSC.Infrastructure;

public sealed class DatabaseHealthQuery(ScoutDbContext db) : IDatabaseHealthQuery
{
    public string? Provider => db.Database.ProviderName;

    public Task<bool> CanConnectAsync(CancellationToken cancellationToken = default) =>
        db.Database.CanConnectAsync(cancellationToken);

    public async Task<CatalogSummary> CountCatalogsAsync(
        CancellationToken cancellationToken = default
    ) =>
        new(
            await db.TrainingLines.CountAsync(cancellationToken),
            await db.Branches.CountAsync(cancellationToken),
            await db.Roles.CountAsync(cancellationToken),
            await db.ScoutGroups.CountAsync(cancellationToken),
            await db.Persons.CountAsync(cancellationToken)
        );
}
