using DSC.Domain.Entities;
using DSC.Seeder;
using DSC.UnitTests.Application;
using Microsoft.EntityFrameworkCore;

namespace DSC.UnitTests.Infrastructure;

[Collection("Training requirements PostgreSQL 5")]
public class DatabaseResetTests(RequirementsPostgres postgres)
{
    [Fact]
    public async Task Reset_DropsExistingDataAndLeavesEveryMigrationApplied()
    {
        await using var dbLease = await postgres.CreateDatabase(seed: false);
        var db = dbLease.Context;
        db.ScoutGroups.Add(new ScoutGroup { Name = "Grupo previo", IsActive = true });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        await DatabaseReset.ResetAsync(db);

        Assert.Equal(0, await db.ScoutGroups.CountAsync());
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
    }

    [Theory]
    [InlineData("Host=localhost;Database=dsc")]
    [InlineData("Host=127.0.0.1;Database=dsc")]
    [InlineData("Host=::1;Database=dsc")]
    public void EnsureLocal_AcceptsLoopbackHosts(string connectionString) =>
        DatabaseReset.EnsureLocal(connectionString);

    [Theory]
    [InlineData("Host=db.example.com;Database=dsc")]
    [InlineData("Host=10.0.0.5;Database=dsc")]
    public void EnsureLocal_RejectsRemoteHosts(string connectionString) =>
        Assert.Throws<InvalidOperationException>(() => DatabaseReset.EnsureLocal(connectionString));
}
