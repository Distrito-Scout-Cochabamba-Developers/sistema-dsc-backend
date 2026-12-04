using DSC.Application.Authorization;
using DSC.Domain.Entities;
using DSC.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace DSC.Seeder;

/// <summary>
/// Los roles no viven en migraciones: se siembran desde el catálogo <see cref="SystemRoles"/> y desde el
/// manifiesto de usuarios de desarrollo.
/// </summary>
public static class RoleSeeder
{
    public static async Task<IReadOnlyDictionary<string, Role>> EnsureRolesAsync(
        ScoutDbContext db,
        IEnumerable<string> codes
    )
    {
        var existing = await db.Roles.ToDictionaryAsync(
            role => role.Code,
            StringComparer.OrdinalIgnoreCase
        );
        var created = new Dictionary<string, Role>(StringComparer.OrdinalIgnoreCase);
        var wanted = SystemRoles
            .All.Concat(codes.Select(code => new SystemRole(code, code)))
            .DistinctBy(role => role.Code, StringComparer.OrdinalIgnoreCase);

        foreach (var wantedRole in wanted)
        {
            if (existing.ContainsKey(wantedRole.Code))
                continue;

            var role = new Role
            {
                Code = wantedRole.Code,
                Name = wantedRole.DisplayName,
                IsActive = true,
            };
            db.Roles.Add(role);
            created[wantedRole.Code] = role;
        }

        var renamed = false;
        foreach (var catalogRole in SystemRoles.All)
        {
            if (
                existing.TryGetValue(catalogRole.Code, out var current)
                && current.Name != catalogRole.DisplayName
            )
            {
                current.Name = catalogRole.DisplayName;
                renamed = true;
            }
        }

        if (created.Count > 0 || renamed)
            await db.SaveChangesAsync();

        return created;
    }
}
