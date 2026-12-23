using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DSC.Infrastructure.Persistence;

public static class ScoutDbMigration
{
    /// <summary>
    /// Aplica las migraciones y recarga los tipos de PostgreSQL. Npgsql los lee al abrir la primera conexión: sin
    /// recargarlos, los enums que crea la migración no se reconocen hasta reiniciar.
    /// </summary>
    public static void MigrateAndReloadTypes(this ScoutDbContext db)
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
