using System.Security.Cryptography;
using System.Text;
using DSC.Application.Files;
using DSC.Domain.Exceptions;
using DSC.Infrastructure.Files;
using DSC.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace DSC.UnitTests.Infrastructure;

/// <summary>
/// Almacenamiento de archivos en disco contra un directorio temporal propio de cada caso.
/// El seam probado es <see cref="IFileStorage"/>; el disco se inspecciona solo para comprobar
/// que el nombre físico no depende del nombre original.
/// </summary>
public sealed class DiskFileStorageTests : IDisposable
{
    internal const string Documents = "TEST_DOCUMENTS";
    internal const string Images = "TEST_IMAGES";

    private static readonly byte[] PdfHeader = "%PDF-1.7\n"u8.ToArray();
    private static readonly byte[] PngHeader = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private static readonly byte[] JpegHeader = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10];
    private static readonly byte[] ZipHeader = [0x50, 0x4B, 0x03, 0x04, 0x14, 0x00];

    private const string DocxType =
        "application/vnd.openxmlformats-officedocument.wordprocessingml.document";
    private const string XlsxType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    private readonly string root = Path.Combine(
        Path.GetTempPath(),
        "dsc-files-" + Guid.NewGuid().ToString("N")
    );
    private readonly ScoutDbContext db = new(
        new DbContextOptionsBuilder<ScoutDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options
    );

    public void Dispose()
    {
        db.Dispose();
        if (Directory.Exists(root))
            Directory.Delete(root, recursive: true);
    }

    private DiskFileStorage Storage(long maxBytes = 50L * 1024 * 1024) =>
        new(
            db,
            new FilePurposeRegistry([
                new FilePurpose(Documents, [FileTypes.Pdf, FileTypes.Word, FileTypes.Excel]),
                new FilePurpose(Images, FileTypes.Images),
            ]),
            new FileStorageOptions { RootPath = root, MaxFileSizeBytes = maxBytes }
        );

    private static MemoryStream Content(byte[] header, int extra = 100) =>
        new([.. header, .. new byte[extra]]);

    [Fact]
    public async Task SaveAsync_StoresPdfUnderGuidNameAndRegistersFileAsset()
    {
        var bytes = PdfHeader.Concat(Encoding.ASCII.GetBytes("contenido del documento")).ToArray();

        var stored = await Storage()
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

        // Un único archivo físico, con nombre GUID y sin rastro del nombre original.
        var physical = Assert.Single(
            Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
        );
        Assert.True(Guid.TryParse(Path.GetFileNameWithoutExtension(physical), out _));
        Assert.DoesNotContain("Informe", physical);
        Assert.Equal(bytes, await File.ReadAllBytesAsync(physical));
    }

    [Fact]
    public async Task StoredFile_CarriesThePersonOfTheUploader()
    {
        db.Users.Add(new DSC.Domain.Entities.User { Id = 7, PersonId = 70 });
        await db.SaveChangesAsync();
        var storage = Storage();

        var stored = await storage.SaveAsync(
            Content(PdfHeader),
            "a.pdf",
            "application/pdf",
            Documents,
            7
        );

        Assert.Equal(70, stored.UploadedByPersonId);
        Assert.Equal(70, (await storage.FindAsync(stored.Id))!.UploadedByPersonId);
        await using var opened = await storage.OpenReadAsync(stored.Id);
        Assert.Equal(70, opened.File.UploadedByPersonId);
    }

    [Theory]
    [InlineData("../../etc/passwd.pdf", "passwd.pdf")]
    [InlineData(@"C:\Windows\System32\evil.pdf", "evil.pdf")]
    [InlineData("a\0b\r\nc.pdf", "abc.pdf")]
    [InlineData("  nombre con  espacios .pdf  ", "nombre con  espacios .pdf")]
    [InlineData("acta‮fdp.pdf", "actafdp.pdf")] // U+202E (RLO) invierte el texto mostrado
    [InlineData("in​forme‍.pdf", "informe.pdf")] // U+200B/U+200D: ancho cero
    [InlineData("﻿informe.pdf", "informe.pdf")] // U+FEFF (BOM / espacio de ancho cero)
    public async Task SaveAsync_SanitizesOriginalNameAndNeverUsesItOnDisk(
        string name,
        string expected
    )
    {
        var stored = await Storage()
            .SaveAsync(Content(PdfHeader), name, "application/pdf", Documents, 1);

        Assert.Equal(expected, stored.OriginalName);
        var physical = Assert.Single(
            Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
        );
        Assert.StartsWith(Path.GetFullPath(root), Path.GetFullPath(physical));
        Assert.True(Guid.TryParse(Path.GetFileNameWithoutExtension(physical), out _));
    }

    [Theory]
    [InlineData("hoja.xlsx", XlsxType)]
    [InlineData("carta.docx", DocxType)]
    public async Task SaveAsync_AcceptsOoxmlDocumentsByExtensionContentTypeAndZipSignature(
        string name,
        string contentType
    )
    {
        var stored = await Storage().SaveAsync(Content(ZipHeader), name, contentType, Documents, 1);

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

        var stored = await Storage().SaveAsync(Content(header), name, contentType, Images, 1);

        Assert.Equal(contentType, stored.ContentType);
    }

    [Fact]
    public async Task SaveAsync_IgnoresContentTypeParametersAndCase()
    {
        var stored = await Storage()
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
            Storage().SaveAsync(new MemoryStream(bytes), name, contentType, purpose, 1)
        );

        // Un rechazo no deja rastro: ni registro ni archivo físico.
        Assert.Empty(await db.Files.ToListAsync());
        Assert.Empty(
            Directory.Exists(root)
                ? Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
                : []
        );
    }

    [Fact]
    public async Task SaveAsync_AcceptsAFileExactlyAtTheLimit()
    {
        var stored = await Storage(maxBytes: 1000)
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
    public async Task SaveAsync_RejectsAKnownLengthStreamOverTheLimitWithoutWritingAnything()
    {
        var ex = await Assert.ThrowsAsync<FileTooLargeException>(() =>
            Storage(maxBytes: 1000)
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
    public async Task SaveAsync_StopsAnUnboundedStreamAtTheLimitAndRemovesThePartialFile()
    {
        // Sin Length (como un cuerpo multipart en curso): el límite se aplica mientras se lee.
        await using var endless = new EndlessStream(PdfHeader);

        await Assert.ThrowsAsync<FileTooLargeException>(() =>
            Storage(maxBytes: 200_000).SaveAsync(endless, "a.pdf", "application/pdf", Documents, 1)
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

        var stored = await Storage()
            .SaveAsync(new NonSeekableStream(bytes), "grande.pdf", "application/pdf", Documents, 1);

        Assert.Equal(bytes.Length, stored.SizeBytes);
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(bytes)), stored.Sha256Hash);
    }

    [Fact]
    public async Task SaveAsync_GivesEachFileItsOwnPhysicalNameEvenWithTheSameOriginalName()
    {
        var storage = Storage();
        var first = await storage.SaveAsync(
            Content(PdfHeader),
            "igual.pdf",
            "application/pdf",
            Documents,
            1
        );
        var second = await storage.SaveAsync(
            Content(PdfHeader),
            "igual.pdf",
            "application/pdf",
            Documents,
            1
        );

        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal(2, Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).Count());
    }

    [Fact]
    public async Task OpenReadAsync_ReturnsTheSavedBytesAndMetadata()
    {
        var bytes = PdfHeader.Concat(Encoding.ASCII.GetBytes("hola")).ToArray();
        var storage = Storage();
        var stored = await storage.SaveAsync(
            new MemoryStream(bytes),
            "a.pdf",
            "application/pdf",
            Documents,
            9
        );

        await using var opened = await storage.OpenReadAsync(stored.Id);

        Assert.Equal(stored, opened.File);
        using var copy = new MemoryStream();
        await opened.Content.CopyToAsync(copy);
        Assert.Equal(bytes, copy.ToArray());
    }

    [Fact]
    public async Task FindAsync_ReturnsMetadataOrNull()
    {
        var storage = Storage();
        var stored = await storage.SaveAsync(
            Content(PdfHeader),
            "a.pdf",
            "application/pdf",
            Documents,
            9
        );

        Assert.Equal(stored, await storage.FindAsync(stored.Id));
        Assert.Null(await storage.FindAsync(stored.Id + 1000));
    }

    [Fact]
    public async Task OpenReadAsync_ThrowsKeyNotFoundWhenTheRecordOrThePhysicalFileIsMissing()
    {
        var storage = Storage();
        await Assert.ThrowsAsync<KeyNotFoundException>(() => storage.OpenReadAsync(12345));

        var stored = await storage.SaveAsync(
            Content(PdfHeader),
            "a.pdf",
            "application/pdf",
            Documents,
            1
        );
        foreach (var physical in Directory.EnumerateFiles(root))
            File.Delete(physical);

        await Assert.ThrowsAsync<KeyNotFoundException>(() => storage.OpenReadAsync(stored.Id));
    }

    [Fact]
    public async Task OpenReadAsync_RefusesAStoragePathThatEscapesTheRoot()
    {
        db.Files.Add(
            new DSC.Domain.Entities.FileAsset
            {
                OriginalName = "x.pdf",
                StoragePath = "../fuera",
                MimeType = "application/pdf",
                Purpose = Documents,
            }
        );
        await db.SaveChangesAsync();
        var id = (await db.Files.SingleAsync()).Id;

        await Assert.ThrowsAsync<KeyNotFoundException>(() => Storage().OpenReadAsync(id));
    }

    [Fact]
    public void Options_ReadFromConfigurationWithA50MbDefault()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(
                new Dictionary<string, string?> { ["FileStorage:RootPath"] = "x" }
            )
            .Build();
        var withLimit = new ConfigurationBuilder()
            .AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["FileStorage:RootPath"] = "y",
                    ["FileStorage:MaxFileSizeBytes"] = "1234",
                }
            )
            .Build();

        Assert.Equal(50L * 1024 * 1024, FileStorageOptions.From(config).MaxFileSizeBytes);
        Assert.Equal("y", FileStorageOptions.From(withLimit).RootPath);
        Assert.Equal(1234, FileStorageOptions.From(withLimit).MaxFileSizeBytes);
    }

    [Theory]
    [InlineData(null, 100)]
    [InlineData("  ", 100)]
    [InlineData("x", 0)]
    [InlineData("x", -5)]
    public void Storage_RefusesToStartWithoutRootPathOrWithANonPositiveLimit(
        string? rootPath,
        long max
    ) =>
        Assert.Throws<InvalidOperationException>(() =>
            new DiskFileStorage(
                db,
                new FilePurposeRegistry([]),
                new FileStorageOptions { RootPath = rootPath, MaxFileSizeBytes = max }
            )
        );

    private void AssertNothingStored()
    {
        Assert.Empty(db.Files.ToList());
        Assert.Empty(
            Directory.Exists(root)
                ? Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
                : []
        );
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

    [Theory]
    [InlineData(true)] // raíz de unidad (C:\ o /)
    [InlineData(false)] // raíz normal con separador final
    public void ResolvePath_StaysUsableWhenTheRootEndsWithASeparator(bool driveRoot)
    {
        var rootPath = Path.GetFullPath(
            driveRoot ? Path.GetPathRoot(Path.GetTempPath())! : root + Path.DirectorySeparatorChar
        );

        var path = DiskFileStorage.ResolvePath(rootPath, "0123456789abcdef");

        Assert.Equal(Path.Combine(rootPath, "0123456789abcdef"), path);
    }

    [Theory]
    [InlineData("..")]
    [InlineData("../fuera")]
    [InlineData(@"..\fuera")]
    [InlineData("a/../../fuera")]
    [InlineData("../raiz-hermana/x")] // comparte prefijo con la raíz: no es hijo suyo
    [InlineData("")]
    [InlineData(".")]
    public void ResolvePath_RejectsKeysThatEscapeTheRoot(string key)
    {
        var rootPath = Path.GetFullPath(root);
        var escaping = key.Replace("raiz-hermana", Path.GetFileName(rootPath) + "-hermana");

        Assert.Throws<InvalidOperationException>(() =>
            DiskFileStorage.ResolvePath(rootPath, escaping)
        );
    }

    [Fact]
    public void ResolvePath_RejectsAnAbsoluteKeyOutsideTheRoot()
    {
        var outside = Path.Combine(Path.GetTempPath(), "fuera.txt");

        Assert.Throws<InvalidOperationException>(() =>
            DiskFileStorage.ResolvePath(Path.GetFullPath(root), outside)
        );
    }

    [Fact]
    public void ResolvePath_WithADriveRoot_NeverResolvesOutsideItNorToTheRootItself()
    {
        var driveRoot = Path.GetPathRoot(Path.GetTempPath())!;

        // ".." no puede subir por encima de una raíz de unidad: el resultado sigue dentro de ella.
        Assert.Equal(
            Path.Combine(driveRoot, "fuera"),
            DiskFileStorage.ResolvePath(driveRoot, "../fuera")
        );
        Assert.Throws<InvalidOperationException>(() =>
            DiskFileStorage.ResolvePath(driveRoot, "a/..")
        );
    }

    [Fact]
    public async Task SaveAsync_RejectsAnUnregisteredPurpose()
    {
        await Assert.ThrowsAsync<ArgumentException>(() =>
            Storage().SaveAsync(Content(PdfHeader), "a.pdf", "application/pdf", "NO_REGISTRADO", 1)
        );
    }
}
