using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DSC.Infrastructure.Persistence;

public static class ScoutDbMigration
{
    /// <summary>
    /// Migra una base cuyas tablas pueden ser anteriores al historial de migraciones: da por aplicada la inicial
    /// para que no intente crearlas otra vez.
    /// </summary>
    public static void MigrateAdoptingExistingSchema(this ScoutDbContext db)
    {
        var hasExistingTables =
            db.Database.SqlQueryRaw<int>(
                    @"SELECT COUNT(*)::int AS ""Value"" FROM information_schema.tables WHERE table_schema = 'public' AND table_name = 'branch'"
                )
                .AsEnumerable()
                .FirstOrDefault() > 0;

        if (hasExistingTables)
        {
            db.Database.ExecuteSqlRaw(
                @"
                CREATE TABLE IF NOT EXISTS ""__EFMigrationsHistory"" (
                    ""MigrationId"" character varying(150) NOT NULL,
                    ""ProductVersion"" character varying(32) NOT NULL,
                    CONSTRAINT ""PK___EFMigrationsHistory"" PRIMARY KEY (""MigrationId"")
                );
                INSERT INTO ""__EFMigrationsHistory"" (""MigrationId"", ""ProductVersion"")
                SELECT '20260826031552_InitialMigration', '9.0.2'
                WHERE NOT EXISTS (
                    SELECT 1 FROM ""__EFMigrationsHistory"" WHERE ""MigrationId"" = '20260826031552_InitialMigration'
                );
                -- Asegurar que la columna username y su índice existan si la tabla user fue creada previamente
                ALTER TABLE ""user"" ADD COLUMN IF NOT EXISTS username VARCHAR(50);
                DO $$
                BEGIN
                    IF NOT EXISTS (SELECT 1 FROM pg_indexes WHERE indexname = 'IX_user_username') THEN
                        CREATE UNIQUE INDEX ""IX_user_username"" ON ""user"" (username);
                    END IF;
                END
                $$;
            "
            );
        }

        db.MigrateAndReloadTypes();
    }

    /// <summary>
    /// Aplica las migraciones y recarga los tipos de PostgreSQL. Npgsql los lee al abrir la primera conexión: sin
    /// recargarlos, los enums que crea la migración no se reconocen hasta reiniciar.
    /// </summary>
    private static void MigrateAndReloadTypes(this ScoutDbContext db)
    {
        db.Database.Migrate();
        if (db.Database.GetDbConnection() is not NpgsqlConnection connection)
            return;

        db.Database.OpenConnection();
        try
        {
            // Actualiza la fuente de datos de esta conexión, que comparte toda la aplicación.
            connection.ReloadTypes();
        }
        finally
        {
            db.Database.CloseConnection();
        }

        // Las conexiones que ya estaban en el pool conservan los tipos anteriores.
        NpgsqlConnection.ClearPool(connection);
    }
}
