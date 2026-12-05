using System.Text.Json;
using DSC.Domain.Entities;
using DSC.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace DSC.Seeder;

/// <summary>
/// Grupos scout y cargos desde <c>scout-catalogs.json</c>. Idempotente: grupos por nombre, cargos por
/// código; no modifica filas existentes.
/// </summary>
public static class ScoutCatalogSeeder
{
    public static async Task SeedAsync(
        ScoutDbContext db,
        ScoutCatalogManifest manifest,
        CancellationToken cancellationToken = default
    )
    {
        var groupNames = await db.ScoutGroups.Select(g => g.Name).ToListAsync(cancellationToken);
        db.ScoutGroups.AddRange(
            manifest
                .ScoutGroups.Where(g => !groupNames.Contains(g.Name))
                .Select(g => new ScoutGroup { Name = g.Name, IsActive = true })
        );

        var positionCodes = await db
            .ScoutPositions.Select(p => p.Code)
            .ToListAsync(cancellationToken);
        db.ScoutPositions.AddRange(
            manifest
                .ScoutPositions.Where(p => !positionCodes.Contains(p.Code))
                .Select(p => new ScoutPosition
                {
                    Code = p.Code,
                    Name = p.Name,
                    Description = p.Description,
                })
        );

        await db.SaveChangesAsync(cancellationToken);
        Console.WriteLine(
            $"Catálogos scout: {manifest.ScoutGroups.Count} grupo(s) y {manifest.ScoutPositions.Count} cargo(s) asegurados."
        );
    }
}

public sealed class ScoutCatalogManifest
{
    public List<SeedScoutGroup> ScoutGroups { get; set; } = [];
    public List<SeedScoutPosition> ScoutPositions { get; set; } = [];

    public static ScoutCatalogManifest Load(string path)
    {
        var manifest =
            JsonSerializer.Deserialize<ScoutCatalogManifest>(
                File.ReadAllText(path),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true }
            ) ?? throw new InvalidOperationException("El catálogo scout está vacío.");

        if (manifest.ScoutGroups.Any(g => string.IsNullOrWhiteSpace(g.Name)))
            throw new InvalidOperationException("Todos los grupos scout requieren name.");
        if (
            manifest.ScoutPositions.Any(p =>
                string.IsNullOrWhiteSpace(p.Code)
                || string.IsNullOrWhiteSpace(p.Name)
                || string.IsNullOrWhiteSpace(p.Description)
            )
        )
            throw new InvalidOperationException(
                "Todos los cargos requieren code, name y description."
            );

        return manifest;
    }
}

public sealed class SeedScoutGroup
{
    public string Name { get; set; } = string.Empty;
}

public sealed class SeedScoutPosition
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
}
