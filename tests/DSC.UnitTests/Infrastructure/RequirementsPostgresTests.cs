using DSC.UnitTests.Application;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DSC.UnitTests.Infrastructure;

[Collection("Training requirements PostgreSQL 2")]
public class RequirementsPostgresTests(RequirementsPostgres postgres)
{
    [Fact]
    public async Task DisposingDatabaseRemovesOnlyThatDatabase()
    {
        var first = await postgres.CreateDatabase(seed: false);
        await using var second = await postgres.CreateDatabase(seed: false);
        var builder = new NpgsqlConnectionStringBuilder(
            first.Context.Database.GetConnectionString()
        );
        var name = builder.Database;
        builder.Database = "postgres";
        await first.DisposeAsync();

        await using var admin = new NpgsqlConnection(builder.ConnectionString);
        await admin.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT count(*) FROM pg_database WHERE datname = @name",
            admin
        );
        command.Parameters.AddWithValue("name", name!);
        Assert.Equal(0L, (long)(await command.ExecuteScalarAsync())!);
        Assert.True(await second.Context.Branches.AnyAsync());
    }

    [Fact]
    public async Task DatabasesAreIsolatedAndEmptyModeHasNoSchema()
    {
        await using var first = await postgres.CreateDatabase(seed: false);
        await using var second = await postgres.CreateDatabase(seed: false);
        await first.Context.Database.ExecuteSqlRawAsync(
            "CREATE TABLE fixture_isolation (id integer)"
        );
        Assert.Equal(
            0L,
            await second
                .Context.Database.SqlQueryRaw<long>(
                    "SELECT count(*) AS \"Value\" FROM information_schema.tables WHERE table_name = 'fixture_isolation'"
                )
                .SingleAsync()
        );
        await using var empty = await postgres.CreateDatabase(migrate: false, seed: false);
        Assert.Equal(
            0L,
            await empty
                .Context.Database.SqlQueryRaw<long>(
                    "SELECT count(*) AS \"Value\" FROM information_schema.tables WHERE table_schema = 'public'"
                )
                .SingleAsync()
        );
        Assert.Empty(await second.Context.TrainingLevels.ToListAsync());
    }

    [Fact]
    public async Task SeedFailureDropsDatabase()
    {
        await using var existing = await postgres.CreateDatabase(seed: false);
        var builder = new NpgsqlConnectionStringBuilder(
            existing.Context.Database.GetConnectionString()
        )
        {
            Database = "postgres",
        };
        await using var admin = new NpgsqlConnection(builder.ConnectionString);
        await admin.OpenAsync();
        await using var count = new NpgsqlCommand(
            "SELECT count(*) FROM pg_database WHERE datname LIKE 'requirements_%'",
            admin
        );
        var before = (long)(await count.ExecuteScalarAsync())!;
        await Assert.ThrowsAnyAsync<Exception>(() =>
            postgres.CreateDatabase(migrate: false, seed: true)
        );
        Assert.Equal(before, (long)(await count.ExecuteScalarAsync())!);
    }
}
