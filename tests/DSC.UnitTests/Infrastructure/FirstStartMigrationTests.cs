using DSC.Domain.Entities;
using DSC.Domain.Enums;
using DSC.Infrastructure;
using DSC.Infrastructure.Persistence;
using DSC.UnitTests.Application;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace DSC.UnitTests.Infrastructure;

/// <summary>Primer arranque: la API migra una base vacía y sigue usándola sin reiniciar.</summary>
[Collection("Training requirements PostgreSQL 2")]
public class FirstStartMigrationTests(RequirementsPostgres postgres)
{
    [Fact]
    public async Task AdoptsTablesThatPredateTheMigrationHistory()
    {
        await using var lease = await postgres.CreateDatabase(migrate: false, seed: false);
        var db = lease.Context;
        await db.GetService<IMigrator>().MigrateAsync("20260826031552_InitialMigration");
        await db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO scout_group (name) VALUES ('Tunari');
            DROP TABLE "__EFMigrationsHistory";
            """
        );

        db.MigrateAdoptingExistingSchema();

        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        Assert.Equal("Tunari", (await db.ScoutGroups.SingleAsync()).Name);
    }

    [Fact]
    public async Task EnumsCreatedByTheMigrationAreReadableOnEveryConnectionWithoutRestarting()
    {
        await using var lease = await postgres.CreateDatabase(migrate: false, seed: false);
        var connectionString = new NpgsqlConnectionStringBuilder(
            lease.Context.Database.GetConnectionString()
        )
        {
            Pooling = true, // Como en la aplicación: las conexiones abiertas antes de migrar se reutilizan.
        }.ConnectionString;
        var services = new ServiceCollection();
        services.AddInfrastructure(connectionString);
        await using var provider = services.BuildServiceProvider();

        await OnTwoConnectionsAsync(db => db.Database.ExecuteSqlRawAsync("SELECT 1"));
        await using (var scope = provider.CreateAsyncScope())
            scope
                .ServiceProvider.GetRequiredService<ScoutDbContext>()
                .MigrateAdoptingExistingSchema();

        await using (var scope = provider.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ScoutDbContext>();
            db.Add(
                new Person
                {
                    IdCard = "99000287",
                    FirstName = "Persona",
                    FirstLastName = "Ficticia",
                    Gender = GenderType.FEMALE,
                    PersonStatus = await db.PersonStatuses.SingleAsync(x => x.Code == "ACTIVE"),
                }
            );
            await db.SaveChangesAsync();
        }
        await OnTwoConnectionsAsync(async db =>
            Assert.Equal(GenderType.FEMALE, (await db.Set<Person>().SingleAsync()).Gender)
        );

        async Task OnTwoConnectionsAsync(Func<ScoutDbContext, Task> action)
        {
            await using var first = provider.CreateAsyncScope();
            await using var second = provider.CreateAsyncScope();
            var contexts = new[] { first, second }
                .Select(x => x.ServiceProvider.GetRequiredService<ScoutDbContext>())
                .ToArray();
            foreach (var db in contexts)
                await db.Database.OpenConnectionAsync();
            foreach (var db in contexts)
                await action(db);
        }
    }
}
