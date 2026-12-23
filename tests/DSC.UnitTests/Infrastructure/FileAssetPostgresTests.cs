using DSC.Application.Files;
using DSC.Domain.Entities;
using DSC.Infrastructure.Files;
using DSC.Infrastructure.Persistence;
using DSC.Infrastructure.Persistence.Repositories;
using DSC.UnitTests.Application;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;

namespace DSC.UnitTests.Infrastructure;

/// <summary>El registro del archivo contra el esquema real de PostgreSQL (migraciones aplicadas).</summary>
[Collection("Training requirements PostgreSQL 5")]
public sealed class FileAssetPostgresTests(RequirementsPostgres postgres) : IDisposable
{
    private readonly string root = Path.Combine(
        Path.GetTempPath(),
        "dsc-files-" + Guid.NewGuid().ToString("N")
    );

    public void Dispose()
    {
        if (Directory.Exists(root))
            Directory.Delete(root, recursive: true);
    }

    private FileIntake Storage(ScoutDbContext db) =>
        new(
            new DiskFileContentStore(new FileStorageOptions { RootPath = root }),
            new FileAssetRepository(db),
            new UserRepository(db),
            new FilePurposeRegistry([new FilePurpose("ACTAS", [FileTypes.Pdf])]),
            new FileIntakeOptions(FileStorageOptions.DefaultMaxFileSizeBytes),
            NullLogger<FileIntake>.Instance
        );

    private static async Task<long> CreateUserAsync(ScoutDbContext db)
    {
        await db.Database.OpenConnectionAsync();
        await ((NpgsqlConnection)db.Database.GetDbConnection()).ReloadTypesAsync();
        var user = new User
        {
            Username = "archivos-195",
            Email = "archivos-195@example.test",
            UserStatus = await db.UserStatuses.FirstAsync(),
            Person = new Person
            {
                IdCard = "99000195",
                FirstName = "Persona",
                FirstLastName = "Ficticia",
                PersonStatus = await db.PersonStatuses.SingleAsync(x => x.Code == "ACTIVE"),
            },
        };
        db.Add(user);
        await db.SaveChangesAsync();
        return user.Id;
    }

    [Fact]
    public async Task SavedFileIsPersistedWithPurposeHashAndUploaderAndCanBeReadBack()
    {
        await using var dbLease = await postgres.CreateDatabase(seed: false);
        var db = dbLease.Context;
        var userId = await CreateUserAsync(db);
        var bytes = "%PDF-1.7 contenido"u8.ToArray();

        var stored = await Storage(db)
            .SaveAsync(new MemoryStream(bytes), "acta.pdf", "application/pdf", "ACTAS", userId);

        await using var fresh = postgres.Open(db.Database.GetConnectionString()!);
        var asset = await fresh.Files.SingleAsync(f => f.Id == stored.Id);
        Assert.Equal("ACTAS", asset.Purpose);
        Assert.Equal(userId, asset.UploadedByUserId);
        Assert.Equal(64, asset.Sha256Hash!.Length);
        Assert.Equal(bytes.Length, asset.FileSizeBytes);
        Assert.Equal("acta.pdf", asset.OriginalName);
        await using var opened = await Storage(fresh).OpenReadAsync(stored.Id);
        Assert.Equal(stored, opened.File);
    }

    [Fact]
    public async Task WhenTheRecordCannotBeSavedThePhysicalFileIsRemoved()
    {
        await using var dbLease = await postgres.CreateDatabase(seed: false);
        var db = dbLease.Context;

        // Usuario inexistente: la clave foránea rechaza el registro después de escribir el archivo.
        await Assert.ThrowsAnyAsync<DbUpdateException>(() =>
            Storage(db)
                .SaveAsync(
                    new MemoryStream("%PDF-1.7"u8.ToArray()),
                    "a.pdf",
                    "application/pdf",
                    "ACTAS",
                    987654
                )
        );

        Assert.Empty(Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task PurposeColumnIsRequiredAndAdditive()
    {
        await using var dbLease = await postgres.CreateDatabase(seed: false);
        var db = dbLease.Context;

        var column = await db
            .Database.SqlQueryRaw<string>(
                "SELECT is_nullable || ':' || character_maximum_length AS \"Value\" FROM information_schema.columns WHERE table_name = 'file' AND column_name = 'purpose'"
            )
            .SingleAsync();

        Assert.Equal("NO:50", column);
    }
}
