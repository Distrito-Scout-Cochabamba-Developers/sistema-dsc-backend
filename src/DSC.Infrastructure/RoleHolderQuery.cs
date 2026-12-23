using DSC.Application.Interfaces;
using DSC.Infrastructure.Persistence;
using DSC.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;

namespace DSC.Infrastructure;

public sealed class RoleHolderQuery(ScoutDbContext db) : IRoleHolderQuery
{
    public async Task<IReadOnlyList<long>> ListActivePersonIdsAsync(
        string roleCode,
        DateOnly asOf,
        CancellationToken cancellationToken
    ) =>
        await db
            .Users.AsNoTracking()
            .Where(user =>
                user.UserStatus.Code == PersonCatalogs.ActiveStatus
                && user.UserRoles.Any(x =>
                    x.Role.Code == roleCode
                    && x.Role.IsActive
                    && x.ValidFrom <= asOf
                    && (x.ValidUntil == null || x.ValidUntil >= asOf)
                )
            )
            .Select(user => user.PersonId)
            .Order()
            .ToListAsync(cancellationToken);
}
