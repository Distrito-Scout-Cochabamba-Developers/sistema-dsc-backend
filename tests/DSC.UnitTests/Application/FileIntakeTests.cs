using System.Security.Cryptography;
using System.Text;
using DSC.Application.Files;
using DSC.Domain.Entities;
using DSC.Domain.Exceptions;
using DSC.Domain.Repositories;
using DSC.Infrastructure.Persistence;
using DSC.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace DSC.UnitTests.Application;

/// <summary>
/// Recepción de archivos a través de <see cref="IFileStorage"/>, en memoria: los bytes van a un almacén falso
/// y el registro a EF Core en memoria. El disco se prueba aparte en <c>DiskFileContentStoreTests</c>.
/// </summary>
public sealed class FileIntakeTests : IDisposable
{
    private const string Documents = "TEST_DOCUMENTS";
    private const string Images = "TEST_IMAGES";

    private static readonly byte[] PdfHeader = "%PDF-1.7\n"u8.ToArray();
    private static readonly byte[] PngHeader = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private static readonly byte[] JpegHeader = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10];

    private const string DocxType =
        "application/vnd.openxmlformats-officedocument.wordprocessingml.document";
    private const string XlsxType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    private readonly InMemoryFileContentStore contents = new();
    private readonly Logs logs = new();
    private readonly ScoutDbContext db = new(
        new DbContextOptionsBuilder<ScoutDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options
    );

    public void Dispose() => db.Dispose();

    private FileIntake Intake(
        long maxBytes = 50L * 1024 * 1024,
        IFileAssetRepository? files = null,
        IUserRepository? users = null
    ) =>
        new(
            contents,
            files ?? new FileAssetRepository(db),
            users ?? new UserRepository(db),
            new FilePurposeRegistry([
                new FilePurpose(Documents, [FileTypes.Pdf, FileTypes.Word, FileTypes.Excel]),
                new FilePurpose(Images, FileTypes.Images),
            ]),
            new FileIntakeOptions(maxBytes),
            logs
        );

    [Fact]
    public async Task SaveAsync_StoresTheBytesAndRegistersTheFileAsset()
    {
        var bytes = PdfHeader.Concat(Encoding.ASCII.GetBytes("contenido del documento")).ToArray();

        var stored = await Intake()
            .SaveAsync(
                new MemoryStream(bytes),
                "Informe final.pdf",
                "application/pdf",
                Documents,
                7
            );

        Assert.True(stored.Id > 0);
        Assert.Equal("Informe final.pdf", stored.OriginalName);
        Assert.Equal("application/pdf", stored.ContentType);
        Assert.Equal(bytes.Length, stored.SizeBytes);
        Assert.Equal(Documents, stored.Purpose);
        Assert.Equal(7, stored.UploadedByUserId);
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(bytes)), stored.Sha256Hash);

        var asset = await db.Files.SingleAsync();
        Assert.Equal(stored.Id, asset.Id);
        Assert.Equal(Documents, asset.Purpose);
        Assert.Equal(7, asset.UploadedByUserId);
        Assert.Equal(bytes, contents.Get(asset.StoragePath));
    }

    [Fact]
    public async Task DiscardAsync_DeletesOnlyTheBytesThatNoRecordUses()
    {
        var intake = Intake();
        var unused = await ReceiveAsync();
        var registered = await ReceiveAsync();
        db.Files.Add(registered.ToAsset());
        await db.SaveChangesAsync();
        Assert.Equal(2, contents.Count);

        await intake.DiscardAsync(unused);
        await intake.DiscardAsync(registered);

        Assert.Equal(1, contents.Count);
        Assert.NotEmpty(contents.Get(registered.StorageKey));

        Task<ReceivedFile> ReceiveAsync() =>
            intake.ReceiveAsync(Content(PdfHeader), "a.pdf", "application/pdf", Documents, 7);
    }

    [Fact]
    public async Task DiscardAsync_KeepsTheBytesWhenItCannotTellIfTheyAreUsed()
    {
        var intake = Intake(files: new FailingFileAssetRepository());
        var file = await intake.ReceiveAsync(
            Content(PdfHeader),
            "a.pdf",
            "application/pdf",
            Documents,
            7
        );

        await intake.DiscardAsync(file);

        Assert.Equal(1, contents.Count);
        AssertLoggedError(file.StorageKey);
    }

    [Fact]
    public async Task DiscardAsync_LogsTheKeyOfTheBytesItCouldNotDelete()
    {
        var intake = Intake();
        var file = await intake.ReceiveAsync(
            Content(PdfHeader),
            "a.pdf",
            "application/pdf",
            Documents,
            7
        );
        contents.FailsToDelete = true;

        await intake.DiscardAsync(file);

        AssertLoggedError(file.StorageKey);
    }

    [Fact]
    public async Task SaveAsync_KeepsTheOriginalErrorAndLogsTheKeyWhenTheBytesCannotBeDeleted()
    {
        contents.FailsToDelete = true;

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Intake(files: new FailingFileAssetRepository())
                .SaveAsync(Content(PdfHeader), "a.pdf", "application/pdf", Documents, 1)
        );

        Assert.Equal("Fallo al guardar el registro.", ex.Message);
        AssertLoggedError(contents.Keys.Single());
    }

    [Fact]
    public async Task StoredFile_CarriesThePersonOfTheUploader()
    {
        db.Users.Add(new User { Id = 7, PersonId = 70 });
        await db.SaveChangesAsync();
        var intake = Intake();

        var stored = await intake.SaveAsync(
            Content(PdfHeader),
            "a.pdf",
            "application/pdf",
            Documents,
            7
        );

        Assert.Equal(70, stored.UploadedByPersonId);
        Assert.Equal(70, (await intake.FindAsync(stored.Id))!.UploadedByPersonId);
        await using var opened = await intake.OpenReadAsync(stored.Id);
        Assert.Equal(70, opened.File.UploadedByPersonId);
    }

    [Theory]
    [InlineData("../../etc/passwd.pdf", "passwd.pdf")]
    [InlineData(@"C:\Windows\System32\evil.pdf", "evil.pdf")]
    [InlineData("a\0b\r\nc.pdf", "abc.pdf")]
    [InlineData("  nombre con  espacios .pdf  ", "nombre con  espacios .pdf")]
    [InlineData("acta\u202Efdp.pdf", "actafdp.pdf")] // U+202E (RLO) invierte el texto mostrado
    [InlineData("in\u200Bforme\u200D.pdf", "informe.pdf")] // U+200B/U+200D: ancho cero
    [InlineData("\uFEFFinforme.pdf", "informe.pdf")] // U+FEFF (BOM / espacio de ancho cero)
    public async Task SaveAsync_SanitizesTheOriginalNameAndNeverUsesItAsTheKey(
        string name,
        string expected
    )
    {
        var stored = await Intake()
            .SaveAsync(Content(PdfHeader), name, "application/pdf", Documents, 1);

        Assert.Equal(expected, stored.OriginalName);
        var asset = await db.Files.SingleAsync();
        Assert.DoesNotContain(Path.GetFileNameWithoutExtension(expected), asset.StoragePath);
    }

    [Fact]
    public async Task SaveAsync_TruncatesALongNameKeepingTheExtension()
    {
        var stored = await Intake()
            .SaveAsync(
                Content(PdfHeader),
                new string('a', 300) + ".pdf",
                "application/pdf",
                Documents,
                1
            );

        Assert.Equal(new string('a', 251) + ".pdf", stored.OriginalName);
    }

    [Theory]
    [InlineData("hoja.xlsx", XlsxType)]
    [InlineData("carta.docx", DocxType)]
    public async Task SaveAsync_AcceptsOoxmlDocuments(string name, string contentType)
    {
        var bytes = contentType == DocxType ? OoxmlFiles.Docx() : OoxmlFiles.Xlsx();

        var stored = await Intake()
            .SaveAsync(new MemoryStream(bytes), name, contentType, Documents, 1);

        Assert.Equal(contentType, stored.ContentType);
    }

    [Theory]
    [InlineData("foto.png", "image/png", "png")]
    [InlineData("foto.JPG", "image/jpeg", "jpeg")]
    [InlineData("foto.jpeg", "image/jpeg", "jpeg")]
    public async Task SaveAsync_AcceptsImagesForAnImagePurpose(
        string name,
        string contentType,
        string kind
    )
    {
        var header = kind == "png" ? PngHeader : JpegHeader;

        var stored = await Intake().SaveAsync(Content(header), name, contentType, Images, 1);

        Assert.Equal(contentType, stored.ContentType);
    }

    [Fact]
    public async Task SaveAsync_IgnoresContentTypeParametersAndCase()
    {
        var stored = await Intake()
            .SaveAsync(
                Content(PdfHeader),
                "a.pdf",
                "Application/PDF; charset=binary",
                Documents,
                1
            );

        Assert.Equal("application/pdf", stored.ContentType);
    }

    public static TheoryData<string, string, byte[], string> Rejected =>
        new()
        {
            // Extensión fuera de la lista blanca del propósito.
            { "script.exe", "application/pdf", PdfHeader, Documents },
            { "sin-extension", "application/pdf", PdfHeader, Documents },
            // Imagen en un propósito que solo admite documentos, y viceversa.
            { "foto.png", "image/png", PngHeader, Documents },
            { "informe.pdf", "application/pdf", PdfHeader, Images },
            // Content-Type declarado que no corresponde a la extensión.
            { "informe.pdf", "image/png", PdfHeader, Documents },
            { "informe.pdf", "application/octet-stream", PdfHeader, Documents },
            { "informe.pdf", "", PdfHeader, Documents },
            // Firma binaria que no corresponde a la extensión (ejecutable disfrazado de PDF).
            { "informe.pdf", "application/pdf", "MZ\u0090\0"u8.ToArray(), Documents },
            { "foto.png", "image/png", JpegHeader, Images },
            { "foto.jpg", "image/jpeg", PngHeader, Images },
            { "hoja.xlsx", XlsxType, PdfHeader, Documents },
            // Documento de Office renombrado o cortado.
            { "hoja.xlsx", XlsxType, OoxmlFiles.Docx(), Documents },
            { "carta.docx", DocxType, OoxmlFiles.Xlsx(), Documents },
            { "hoja.xlsx", XlsxType, OoxmlFiles.Xlsx()[..^30], Documents },
            // Archivo vacío o más corto que la firma.
            { "informe.pdf", "application/pdf", [], Documents },
            { "informe.pdf", "application/pdf", "%P"u8.ToArray(), Documents },
        };

    [Theory]
    [MemberData(nameof(Rejected))]
    public async Task SaveAsync_RejectsWhenExtensionContentTypeAndSignatureDoNotAgree(
        string name,
        string contentType,
        byte[] bytes,
        string purpose
    )
    {
        await Assert.ThrowsAsync<InvalidFileException>(() =>
            Intake().SaveAsync(new MemoryStream(bytes), name, contentType, purpose, 1)
        );

        AssertNothingStored();
    }

    [Fact]
    public async Task SaveAsync_AcceptsAFileExactlyAtTheLimit()
    {
        var stored = await Intake(maxBytes: 1000)
            .SaveAsync(
                Content(PdfHeader, 1000 - PdfHeader.Length),
                "a.pdf",
                "application/pdf",
                Documents,
                1
            );

        Assert.Equal(1000, stored.SizeBytes);
    }

    [Fact]
    public async Task SaveAsync_RejectsAKnownLengthStreamOverTheLimitWithoutStoringAnything()
    {
        var ex = await Assert.ThrowsAsync<FileTooLargeException>(() =>
            Intake(maxBytes: 1000)
                .SaveAsync(
                    Content(PdfHeader, 1001 - PdfHeader.Length),
                    "a.pdf",
                    "application/pdf",
                    Documents,
                    1
                )
        );

        Assert.Equal(1000, ex.MaxFileSizeBytes);
        AssertNothingStored();
    }

    [Fact]
    public async Task SaveAsync_StopsAnUnboundedStreamAtTheLimitAndStoresNothing()
    {
        // Sin Length (como un cuerpo multipart en curso): el límite se aplica mientras se lee.
        await using var endless = new EndlessStream(PdfHeader);

        await Assert.ThrowsAsync<FileTooLargeException>(() =>
            Intake(maxBytes: 200_000).SaveAsync(endless, "a.pdf", "application/pdf", Documents, 1)
        );

        Assert.True(
            endless.BytesServed < 200_000 + 2 * 81920,
            "Siguió leyendo mucho después del límite."
        );
        AssertNothingStored();
    }

    [Fact]
    public async Task SaveAsync_HashesLargeStreamsThatAreNotSeekable()
    {
        var bytes = PdfHeader
            .Concat(new byte[1_000_000].Select((_, i) => (byte)(i * 31)))
            .ToArray();

        var stored = await Intake()
            .SaveAsync(new NonSeekableStream(bytes), "grande.pdf", "application/pdf", Documents, 1);

        Assert.Equal(bytes.Length, stored.SizeBytes);
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(bytes)), stored.Sha256Hash);
        Assert.Equal(bytes, contents.Get((await db.Files.SingleAsync()).StoragePath));
    }

    [Fact]
    public async Task SaveAsync_GivesEachFileItsOwnRecordAndContentEvenWithTheSameOriginalName()
    {
        var intake = Intake();
        var first = await intake.SaveAsync(
            Content(PdfHeader),
            "igual.pdf",
            "application/pdf",
            Documents,
            1
        );
        var second = await intake.SaveAsync(
            Content(PdfHeader),
            "igual.pdf",
            "application/pdf",
            Documents,
            1
        );

        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal(2, contents.Count);
    }

    [Fact]
    public async Task SaveAsync_RejectsAnUnknownPurposeWithoutStoringAnything()
    {
        await Assert.ThrowsAsync<InvalidFileException>(() =>
            Intake().SaveAsync(Content(PdfHeader), "a.pdf", "application/pdf", "NO_REGISTRADO", 1)
        );

        AssertNothingStored();
    }

    [Fact]
    public async Task SaveAsync_DeletesTheStoredBytesWhenTheRecordCannotBeSaved()
    {
        var intake = Intake(files: new FailingFileAssetRepository());

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            intake.SaveAsync(Content(PdfHeader), "a.pdf", "application/pdf", Documents, 1)
        );

        Assert.Equal(0, contents.Count);
    }

    [Fact]
    public async Task SaveAsync_KeepsTheBytesOfARegisteredFileWhenReadingItBackFails()
    {
        var intake = Intake(users: new FailingUserRepository());

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            intake.SaveAsync(Content(PdfHeader), "a.pdf", "application/pdf", Documents, 7)
        );

        var asset = await db.Files.SingleAsync();
        Assert.Equal(PdfHeader.Length + 100, contents.Get(asset.StoragePath).Length);
    }

    [Fact]
    public async Task OpenReadAsync_ReturnsTheSavedBytesAndMetadata()
    {
        var bytes = PdfHeader.Concat(Encoding.ASCII.GetBytes("hola")).ToArray();
        var intake = Intake();
        var stored = await intake.SaveAsync(
            new MemoryStream(bytes),
            "a.pdf",
            "application/pdf",
            Documents,
            9
        );

        await using var opened = await intake.OpenReadAsync(stored.Id);

        Assert.Equal(stored, opened.File);
        using var copy = new MemoryStream();
        await opened.Content.CopyToAsync(copy);
        Assert.Equal(bytes, copy.ToArray());
    }

    [Fact]
    public async Task FindAsync_ReturnsMetadataOrNull()
    {
        var intake = Intake();
        var stored = await intake.SaveAsync(
            Content(PdfHeader),
            "a.pdf",
            "application/pdf",
            Documents,
            9
        );

        Assert.Equal(stored, await intake.FindAsync(stored.Id));
        Assert.Null(await intake.FindAsync(stored.Id + 1000));
    }

    [Fact]
    public async Task OpenReadAsync_ThrowsKeyNotFoundWhenTheRecordOrTheContentIsMissing()
    {
        var intake = Intake();
        await Assert.ThrowsAsync<KeyNotFoundException>(() => intake.OpenReadAsync(12345));

        var stored = await intake.SaveAsync(
            Content(PdfHeader),
            "a.pdf",
            "application/pdf",
            Documents,
            1
        );
        contents.Remove((await db.Files.SingleAsync()).StoragePath);

        await Assert.ThrowsAsync<KeyNotFoundException>(() => intake.OpenReadAsync(stored.Id));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void Options_RefuseANonPositiveLimitWithoutMentioningConfiguration(long max)
    {
        var ex = Assert.Throws<ArgumentOutOfRangeException>(() => new FileIntakeOptions(max));

        Assert.DoesNotContain("FileStorage", ex.Message);
    }

    private static MemoryStream Content(byte[] header, int extra = 100) =>
        new([.. header, .. new byte[extra]]);

    private void AssertLoggedError(string storageKey)
    {
        var (level, message) = Assert.Single(logs.Entries);
        Assert.Equal(LogLevel.Error, level);
        Assert.Contains(storageKey, message);
    }

    private sealed class Logs : ILogger<FileIntake>
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter
        ) => Entries.Add((logLevel, formatter(state, exception)));
    }

    private void AssertNothingStored()
    {
        Assert.Empty(db.Files.ToList());
        Assert.Equal(0, contents.Count);
    }

    private sealed class NonSeekableStream(byte[] bytes) : Stream
    {
        private readonly MemoryStream inner = new(bytes);
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush() { }

        public override int Read(byte[] buffer, int offset, int count) =>
            inner.Read(buffer, offset, count);

        public override long Seek(long offset, SeekOrigin origin) =>
            throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) =>
            throw new NotSupportedException();
    }

    private sealed class EndlessStream(byte[] header) : Stream
    {
        private long position;
        public long BytesServed => position;
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush() { }

        public override int Read(byte[] buffer, int offset, int count)
        {
            for (var i = 0; i < count; i++)
                buffer[offset + i] = position + i < header.Length ? header[position + i] : (byte)0;
            position += count;
            return count;
        }

        public override long Seek(long offset, SeekOrigin origin) =>
            throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) =>
            throw new NotSupportedException();
    }

    private sealed class FailingFileAssetRepository : IFileAssetRepository
    {
        public Task AddAsync(FileAsset file, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("Fallo al guardar el registro.");

        public Task<FileAsset?> FindAsync(long id, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<bool> IsRegisteredAsync(
            string storagePath,
            CancellationToken cancellationToken
        ) => throw new NotSupportedException();
    }

    private sealed class FailingUserRepository : IUserRepository
    {
        public Task<User?> GetByIdentifierWithRolesAsync(
            string identifier,
            CancellationToken cancellationToken
        ) => throw new NotSupportedException();

        public Task<long?> FindPersonIdAsync(long userId, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("Fallo al leer el usuario.");

        public Task<Person?> FindPersonAsync(long userId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class InMemoryFileContentStore : IFileContentStore
    {
        private readonly Dictionary<string, byte[]> stored = [];

        public int Count => stored.Count;
        public IEnumerable<string> Keys => stored.Keys;
        public bool FailsToDelete { get; set; }

        public byte[] Get(string key) => stored[key];

        public void Remove(string key) => stored.Remove(key);

        public async Task<string> SaveAsync(
            Stream content,
            CancellationToken cancellationToken = default
        )
        {
            using var copy = new MemoryStream();
            await content.CopyToAsync(copy, cancellationToken);
            var key = Guid.NewGuid().ToString("N");
            stored[key] = copy.ToArray();
            return key;
        }

        public Task<Stream> OpenReadAsync(
            string key,
            CancellationToken cancellationToken = default
        ) =>
            stored.TryGetValue(key, out var bytes)
                ? Task.FromResult<Stream>(new MemoryStream(bytes, writable: false))
                : throw new KeyNotFoundException(IFileStorage.FileNotFoundMessage);

        public Task DeleteAsync(string key, CancellationToken cancellationToken = default)
        {
            if (FailsToDelete)
                throw new IOException("Archivo en uso.");
            stored.Remove(key);
            return Task.CompletedTask;
        }
    }
}
