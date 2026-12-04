using DSC.Application.Authorization;
using DSC.Domain.Entities;
using DSC.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace DSC.Seeder;

/// <summary>
/// Crea los roles que faltan. Los roles no viven en migraciones: se siembran desde el catálogo
/// <see cref="SystemRoles"/> y desde el manifiesto de usuarios de desarrollo.
/// </summary>
public static class RoleSeeder
{
    /// <summary>
    /// Garantiza que existan todos los roles del catálogo y un rol por cada código indicado (con su código
    /// como nombre si no está en el catálogo). Devuelve solo los roles creados en esta llamada; los
    /// existentes no se modifican.
    /// </summary>
    public static async Task<IReadOnlyDictionary<string, Role>> EnsureRolesAsync(
        ScoutDbContext db,
        IEnumerable<string> codes
    )
    {
        var existing = await db
            .Roles.Select(role => role.Code)
            .ToHashSetAsync(StringComparer.OrdinalIgnoreCase);
        var created = new Dictionary<string, Role>(StringComparer.OrdinalIgnoreCase);
        var wanted = SystemRoles
            .All.Concat(codes.Select(code => new SystemRole(code, code)))
            .DistinctBy(role => role.Code, StringComparer.OrdinalIgnoreCase);

        foreach (var wantedRole in wanted)
        {
            if (existing.Contains(wantedRole.Code))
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

        if (created.Count > 0)
            await db.SaveChangesAsync();

        return created;
    }
}
