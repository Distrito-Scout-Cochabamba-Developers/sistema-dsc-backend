using DSC.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DSC.UnitTests.Api;

internal static class PostgresTestExtensions
{
    /// <summary>Espera a que otra conexión quede detenida por un bloqueo de <paramref name="blocker"/>.</summary>
    public static async Task AssertBlockedByAsync(this ScoutDbContext db, ScoutDbContext blocker)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        await using var observer = new NpgsqlConnection(db.Database.GetConnectionString());
        await observer.OpenAsync(timeout.Token);
        await using var command = new NpgsqlCommand(
            "SELECT EXISTS (SELECT 1 FROM pg_stat_activity WHERE @pid = ANY(pg_blocking_pids(pid)))",
            observer
        );
        command.Parameters.AddWithValue(
            "pid",
            ((NpgsqlConnection)blocker.Database.GetDbConnection()).ProcessID
        );
        while (!(bool)(await command.ExecuteScalarAsync(timeout.Token))!)
            await Task.Delay(25, timeout.Token);
    }

    public static Task WithdrawLevelAsync(
        this ScoutDbContext db,
        long personId,
        string levelCode,
        long withdrawnByUserId
    ) =>
        db.Database.ExecuteSqlAsync(
            $"""
            UPDATE scout_leader_training_level
            SET withdrawn_at = now(), withdrawn_by_user_id = {withdrawnByUserId}, withdrawal_reason = 'Error'
            WHERE person_id = {personId} AND withdrawn_at IS NULL
                AND training_level_id = (SELECT id FROM training_level WHERE code = {levelCode})
            """
        );
}
