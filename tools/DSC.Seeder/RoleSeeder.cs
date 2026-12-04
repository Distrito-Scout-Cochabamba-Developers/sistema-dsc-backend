using DSC.Application.Authorization;
using DSC.Domain.Entities;
using DSC.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace DSC.Seeder;

/// <summary>
/// Crea los roles que faltan. Los roles no viven en migraciones: se siembran desde el manifiesto de
/// usuarios de desarrollo y, en producción, desde este mismo seeder.
/// </summary>
public static class RoleSeeder
{
    /// <summary>
    /// Nombre visible de los roles que lo tienen definido; el resto usa su código como nombre.
    /// </summary>
    private static readonly Dictionary<string, string> DisplayNames = new(
        StringComparer.OrdinalIgnoreCase
    )
    {
        ["DISTRICT_TRAINING_MANAGER"] = "Responsable de Formación Distrital",
    };

    /// <summary>
    /// Roles base del sistema: los que las constantes de <c>DSC.Application.Authorization</c> usan para
    /// autorizar casos de uso. Se crean siempre, aunque ningún usuario del manifiesto los tenga.
    /// </summary>
    public static readonly IReadOnlyList<string> SystemRoleCodes =
    [
        CatalogAdminRoles.Admin,
        CatalogAdminRoles.DistrictSecretary,
        TrainingLevelAdminRoles.AdultResourcesCoordinator,
        TrainingLevelAdminRoles.DistrictDirector,
        TrainingLevelConfirmationRoles.DistrictTrainingManager,
    ];

    /// <summary>
    /// Garantiza que existan los roles base del sistema y un rol por cada código indicado. Devuelve solo
    /// los roles creados en esta llamada; los existentes no se modifican.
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

        foreach (
            var code in SystemRoleCodes.Concat(codes).Distinct(StringComparer.OrdinalIgnoreCase)
        )
        {
            if (existing.Contains(code))
                continue;

            var role = new Role
            {
                Code = code,
                Name = DisplayNames.GetValueOrDefault(code, code),
                IsActive = true,
            };
            db.Roles.Add(role);
            created[code] = role;
        }

        if (created.Count > 0)
            await db.SaveChangesAsync();

        return created;
    }
}
