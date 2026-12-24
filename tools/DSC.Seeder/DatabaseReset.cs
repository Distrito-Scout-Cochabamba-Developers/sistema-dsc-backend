using DSC.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DSC.Seeder;

/// <summary>
/// Borra la base local y la recrea con todas las migraciones (<c>--reset</c>).
/// </summary>
public static class DatabaseReset
{
    private static readonly string[] LocalHosts = ["localhost", "127.0.0.1", "::1"];

    internal static bool IsLocal(string connectionString) =>
        LocalHosts.Contains(
            new NpgsqlConnectionStringBuilder(connectionString).Host,
            StringComparer.OrdinalIgnoreCase
        );

    public static void EnsureLocal(string connectionString)
    {
        var host = new NpgsqlConnectionStringBuilder(connectionString).Host ?? string.Empty;
        if (!IsLocal(connectionString))
            throw new InvalidOperationException(
                $"--reset solo borra bases locales; el host configurado es '{host}'."
            );
    }

    public static async Task ResetAsync(ScoutDbContext db)
    {
        await db.Database.EnsureDeletedAsync();
        Console.WriteLine("Base eliminada.");

        await db.Database.MigrateAsync();
        var applied = (await db.Database.GetAppliedMigrationsAsync()).Count();
        Console.WriteLine($"Migraciones aplicadas: {applied}.");

        // Los tipos enum de PostgreSQL (gender_type) se crean en la migración; Npgsql debe recargarlos.
        await db.Database.OpenConnectionAsync();
        try
        {
            await ((NpgsqlConnection)db.Database.GetDbConnection()).ReloadTypesAsync();
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }
}
