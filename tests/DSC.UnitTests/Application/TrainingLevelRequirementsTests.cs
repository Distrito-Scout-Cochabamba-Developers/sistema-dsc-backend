using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using DSC.Application.Commands;
using DSC.Application.DTOs;
using DSC.Application.Queries;
using DSC.Domain.Entities;
using DSC.Domain.Enums;
using DSC.Domain.Exceptions;
using DSC.Infrastructure.Persistence;
using DSC.Infrastructure.Persistence.Repositories;
using DSC.UnitTests.Domain;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DSC.UnitTests.Application;

[Collection("Training requirements PostgreSQL 4")]
public class TrainingLevelRequirementsTests(RequirementsPostgres postgres)
{
    [Fact]
    public async Task ConfigureInsigniaDeMadera_ReadsTwelveTotalTwoMinimumAndFourEligibleModules()
    {
        await using var dbLease = await postgres.CreateDatabase();
        var db = dbLease.Context;
        await new ConfigureTrainingLevelRequirementsCommandHandler(
            new TrainingLevelRepository(db)
        ).HandleAsync(
            ScoutTrainingCatalog.LevelCode,
            new(12, 2, ScoutTrainingCatalog.MandatoryIds)
        );

        await using var reader = postgres.Open(db.Database.GetConnectionString()!);
        var result = await new GetTrainingLevelRequirementsQueryHandler(
            new TrainingLevelRepository(reader)
        ).HandleAsync(ScoutTrainingCatalog.LevelCode);

        Assert.Equal(12, result.Modules!.TotalModulesCount);
        Assert.Equal(2, result.Modules.MinMandatoryModulesCount);
        Assert.Equal(
            new long[] { 1, 2, 3, 4 },
            result.Modules.MandatoryModules.Select(m => m.Id).Order()
        );
        Assert.Equal(
            new[]
            {
                "Ciclo de programa",
                "Impacto ambiental en actividades Scouts",
                "Primeros auxilios",
                "Responsabilidad legal del dirigente",
            },
            result.Modules.MandatoryModules.Select(m => m.Name).Order()
        );
    }

    public static IEnumerable<object?[]> InvalidConfigurations =>
        [
            [null],
            [new WriteTrainingLevelRequirementsDto(null, 2, ScoutTrainingCatalog.MandatoryIds)],
            [new WriteTrainingLevelRequirementsDto(12, null, ScoutTrainingCatalog.MandatoryIds)],
            [new WriteTrainingLevelRequirementsDto(12, 2, null)],
            [new WriteTrainingLevelRequirementsDto(12, 2, [-1L])],
            [new WriteTrainingLevelRequirementsDto(12, 2, [0L])],
            [new WriteTrainingLevelRequirementsDto(12, 2, [1L, 1L])],
            [new WriteTrainingLevelRequirementsDto(12, 2, [1L, 9999L])],
        ];

    [Fact]
    public async Task ReplaceSelection_TrimsCodesAndRepeatedWritesDoNotAccumulateModules()
    {
        await using var dbLease = await postgres.CreateDatabase();
        var db = dbLease.Context;
        var handler = new ConfigureTrainingLevelRequirementsCommandHandler(
            new TrainingLevelRepository(db)
        );
        await handler.HandleAsync(
            ScoutTrainingCatalog.LevelCode,
            new(12, 2, ScoutTrainingCatalog.MandatoryIds)
        );
        // Cambio administrativo de configuración, no evaluación de aprobaciones individuales.
        var replacement = new WriteTrainingLevelRequirementsDto(12, 2, [3L, 4L]);
        await handler.HandleAsync(ScoutTrainingCatalog.LevelCode, replacement);
        await handler.HandleAsync(ScoutTrainingCatalog.LevelCode, replacement);

        await using var reader = postgres.Open(db.Database.GetConnectionString()!);
        var result = await new GetTrainingLevelRequirementsQueryHandler(
            new TrainingLevelRepository(reader)
        ).HandleAsync(ScoutTrainingCatalog.LevelCode);
        Assert.Equal(
            new long[] { 3, 4 },
            result.Modules!.MandatoryModules.Select(m => m.Id).Order()
        );
        Assert.Equal(12, result.Modules.TotalModulesCount);
        Assert.Equal(2, result.Modules.MinMandatoryModulesCount);
    }

    [Fact]
    public async Task ClearModuleCriterion_ReturnsExplicitZeroConfigurationRatherThanUnconfiguredLevel()
    {
        await using var dbLease = await postgres.CreateDatabase();
        var db = dbLease.Context;
        var handler = new ConfigureTrainingLevelRequirementsCommandHandler(
            new TrainingLevelRepository(db)
        );
        await handler.HandleAsync(
            ScoutTrainingCatalog.LevelCode,
            new(12, 2, ScoutTrainingCatalog.MandatoryIds)
        );
        await handler.HandleAsync(ScoutTrainingCatalog.LevelCode, new(0, 0, []));
        await using var reader = postgres.Open(db.Database.GetConnectionString()!);
        var modules = (
            await new GetTrainingLevelRequirementsQueryHandler(
                new TrainingLevelRepository(reader)
            ).HandleAsync(ScoutTrainingCatalog.LevelCode)
        ).Modules!;
        Assert.NotNull(modules);
        Assert.Equal(0, modules.TotalModulesCount);
        Assert.Equal(0, modules.MinMandatoryModulesCount);
        Assert.Empty(modules.MandatoryModules);
    }

    [Theory]
    [MemberData(nameof(InvalidConfigurations))]
    public async Task InvalidConfiguration_DoesNotReplaceExistingInsigniaDeMaderaRequirements(
        WriteTrainingLevelRequirementsDto request
    )
    {
        await using var dbLease = await postgres.CreateDatabase();
        var db = dbLease.Context;
        var handler = new ConfigureTrainingLevelRequirementsCommandHandler(
            new TrainingLevelRepository(db)
        );
        await handler.HandleAsync(
            ScoutTrainingCatalog.LevelCode,
            new(12, 2, ScoutTrainingCatalog.MandatoryIds)
        );

        await Assert.ThrowsAsync<RequestValidationException>(() =>
            handler.HandleAsync(ScoutTrainingCatalog.LevelCode, request)
        );

        await using var reader = postgres.Open(db.Database.GetConnectionString()!);
        var modules = (
            await new GetTrainingLevelRequirementsQueryHandler(
                new TrainingLevelRepository(reader)
            ).HandleAsync(ScoutTrainingCatalog.LevelCode)
        ).Modules!;
        Assert.Equal(12, modules.TotalModulesCount);
        Assert.Equal(2, modules.MinMandatoryModulesCount);
        Assert.Equal(new long[] { 1, 2, 3, 4 }, modules.MandatoryModules.Select(m => m.Id).Order());
    }
}

[CollectionDefinition("Training requirements PostgreSQL")]
public class RequirementsPostgresCollection : ICollectionFixture<RequirementsPostgres>;

[CollectionDefinition("Training requirements PostgreSQL 2")]
public class RequirementsPostgresCollection2 : ICollectionFixture<RequirementsPostgres>;

[CollectionDefinition("Training requirements PostgreSQL 3")]
public class RequirementsPostgresCollection3 : ICollectionFixture<RequirementsPostgres>;

[CollectionDefinition("Training requirements PostgreSQL 4")]
public class RequirementsPostgresCollection4 : ICollectionFixture<RequirementsPostgres>;

[CollectionDefinition("Training requirements PostgreSQL 5")]
public class RequirementsPostgresCollection5 : ICollectionFixture<RequirementsPostgres>;

[CollectionDefinition("Training requirements PostgreSQL 6")]
public class RequirementsPostgresCollection6 : ICollectionFixture<RequirementsPostgres>;

// Un clúster por colección; una base independiente por caso. Nunca carga .env ni Program.
public sealed class RequirementsPostgres : IDisposable
{
    private readonly string directory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Temp",
        "opencode",
        "dsc-requirements-" + Guid.NewGuid().ToString("N")
    );
    private readonly string bin =
        Environment.GetEnvironmentVariable("DSC_TEST_PG_BIN")
        ?? @"C:\Program Files\PostgreSQL\17\bin";
    private readonly string connection;
    private bool started;
    private bool templateReady;
    private readonly SemaphoreSlim templateLock = new(1, 1);

    public RequirementsPostgres()
    {
        Directory.CreateDirectory(directory);
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        try
        {
            Run(
                "initdb",
                "-D",
                Path.Combine(directory, "data"),
                "-U",
                "postgres",
                "--auth=trust",
                "--encoding=UTF8",
                "--no-locale"
            );
            Run(
                "pg_ctl",
                "-D",
                Path.Combine(directory, "data"),
                "-l",
                Path.Combine(directory, "postgres.log"),
                "-o",
                $"-h 127.0.0.1 -p {port}",
                "-w",
                "start"
            );
        }
        catch
        {
            Console.Error.WriteLine($"PostgreSQL startup failed; artifacts retained: {directory}");
            throw;
        }
        started = true;
        connection =
            $"Host=127.0.0.1;Port={port};Username=postgres;Database=postgres;Pooling=false;Timeout=10";
    }

    private void Run(string name, params string[] arguments) => Run(name, 60_000, arguments);

    private void Run(string name, int timeoutMs, params string[] arguments)
    {
        var info = new ProcessStartInfo(
            Path.Combine(bin, name + (OperatingSystem.IsWindows() ? ".exe" : ""))
        )
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var argument in arguments)
            info.ArgumentList.Add(argument);
        using var process =
            Process.Start(info) ?? throw new InvalidOperationException($"Cannot start {name}");
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(timeoutMs))
        {
            process.Kill();
            throw new TimeoutException($"{name} timed out. Artifacts: {directory}");
        }
        if (process.ExitCode != 0)
            throw new InvalidOperationException(
                $"{name} failed: {output.GetAwaiter().GetResult()} {error.GetAwaiter().GetResult()}"
            );
    }

    internal ScoutDbContext Open(string connectionString) =>
        new(
            new DbContextOptionsBuilder<ScoutDbContext>()
                .UseNpgsql(connectionString, options => options.MapEnum<GenderType>("gender_type"))
                .Options
        );

    internal async Task<DatabaseLease> CreateDatabase(bool migrate = true, bool seed = true)
    {
        if (migrate)
        {
            await templateLock.WaitAsync();
            try
            {
                if (!templateReady)
                {
                    await using var admin = new NpgsqlConnection(connection);
                    await admin.OpenAsync();
                    await using var create = new NpgsqlCommand(
                        "CREATE DATABASE requirements_template",
                        admin
                    );
                    await create.ExecuteNonQueryAsync();
                    try
                    {
                        await using var template = Open(
                            new NpgsqlConnectionStringBuilder(connection)
                            {
                                Database = "requirements_template",
                            }.ConnectionString
                        );
                        await template.Database.MigrateAsync();
                        templateReady = true;
                    }
                    catch
                    {
                        try
                        {
                            await using var drop = new NpgsqlCommand(
                                "DROP DATABASE IF EXISTS requirements_template WITH (FORCE)",
                                admin
                            );
                            await drop.ExecuteNonQueryAsync();
                        }
                        catch (Exception cleanup)
                        {
                            Console.Error.WriteLine($"Template cleanup failed: {cleanup}");
                        }
                        throw;
                    }
                }
            }
            finally
            {
                templateLock.Release();
            }
        }
        var name = "requirements_" + Guid.NewGuid().ToString("N");
        await using (var admin = new NpgsqlConnection(connection))
        {
            await admin.OpenAsync();
            await using var command = new NpgsqlCommand(
                $"CREATE DATABASE {name}" + (migrate ? " TEMPLATE requirements_template" : ""),
                admin
            );
            await command.ExecuteNonQueryAsync();
        }
        var databaseConnection = new NpgsqlConnectionStringBuilder(connection)
        {
            Database = name,
        }.ConnectionString;
        var db = Open(databaseConnection);
        var lease = new DatabaseLease(db, connection, name);
        try
        {
            if (seed)
                await Seed(db);
            return lease;
        }
        catch
        {
            try
            {
                await lease.DisposeAsync();
            }
            catch (Exception cleanup)
            {
                Console.Error.WriteLine($"Database cleanup failed: {cleanup}");
            }
            throw;
        }
    }

    internal sealed class DatabaseLease(ScoutDbContext context, string adminConnection, string name)
        : IAsyncDisposable
    {
        private bool disposed;
        public ScoutDbContext Context { get; } = context;

        public async ValueTask DisposeAsync()
        {
            if (disposed)
                return;
            await Context.DisposeAsync();
            await using var admin = new NpgsqlConnection(adminConnection);
            await admin.OpenAsync();
            await using var command = new NpgsqlCommand(
                $"DROP DATABASE IF EXISTS {name} WITH (FORCE)",
                admin
            );
            await command.ExecuteNonQueryAsync();
            disposed = true;
        }
    }

    internal static async Task Seed(ScoutDbContext db)
    {
        await db.Database.ExecuteSqlRawAsync(
            """
            DO $$
            BEGIN
                IF EXISTS (
                    SELECT 1 FROM information_schema.columns
                    WHERE table_schema = 'public' AND table_name = 'training_module' AND column_name = 'code'
                ) THEN
                    ALTER TABLE training_module ALTER COLUMN code SET DEFAULT substr(gen_random_uuid()::text, 1, 25);
                END IF;
            END $$;
            """
        );

        var line = new TrainingLine(1, "PJ", "Programa de Jóvenes");
        db.TrainingLevels.Add(
            new TrainingLevel(1, ScoutTrainingCatalog.LevelCode, "Insignia de Madera I-II", line)
        );
        var modules = ScoutTrainingCatalog
            .Mandatory()
            .Concat(ScoutTrainingCatalog.Voluntary())
            .ToArray();
        db.TrainingModules.AddRange(modules);
        db.TrainingModuleLines.AddRange(
            modules.Select(module => new TrainingModuleLine
            {
                TrainingModule = module,
                TrainingLine = line,
            })
        );
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
    }

    // Si pg_ctl no confirma la parada, conservar el clúster; nunca terminar un PID reutilizable.
    private void Stop()
    {
        var data = Path.Combine(directory, "data");
        foreach (var mode in new[] { "fast", "immediate" })
        {
            try
            {
                Run("pg_ctl", 30_000, "-D", data, "-m", mode, "-w", "stop");
                return;
            }
            catch (Exception ex) when (ex is TimeoutException or InvalidOperationException)
            {
                Console.WriteLine(
                    $"pg_ctl stop -m {mode} failed for {directory}: {ex.GetType().Name}"
                );
            }
        }
        throw new InvalidOperationException(
            $"Cannot verify PostgreSQL stopped. Artifacts: {directory}"
        );
    }

    public void Dispose()
    {
        if (started)
        {
            started = false;
            Stop();
        }
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                Directory.Delete(directory, recursive: true);
                break;
            }
            catch (IOException) when (attempt < 4)
            {
                Thread.Sleep(250);
            }
        }
    }
}
