using DSC.Infrastructure.Files;
using Microsoft.Extensions.Configuration;

namespace DSC.UnitTests.Infrastructure;

/// <summary>El adaptador de disco contra un directorio temporal propio de cada caso.</summary>
public sealed class DiskFileContentStoreTests : IDisposable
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

    private DiskFileContentStore Store() => new(new FileStorageOptions { RootPath = root });

    private IEnumerable<string> PhysicalFiles() =>
        Directory.Exists(root)
            ? Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            : [];

    [Fact]
    public async Task SaveAsync_WritesUnderAGuidNameInsideTheRootAndOpenReadReturnsTheBytes()
    {
        var bytes = "%PDF-1.7 contenido"u8.ToArray();
        var store = Store();

        var key = await store.SaveAsync(new MemoryStream(bytes));

        var physical = Assert.Single(PhysicalFiles());
        Assert.Equal(Path.Combine(Path.GetFullPath(root), key), physical);
        Assert.True(Guid.TryParse(key, out _));
        Assert.Equal(bytes, await File.ReadAllBytesAsync(physical));
        await using var opened = await store.OpenReadAsync(key);
        using var copy = new MemoryStream();
        await opened.CopyToAsync(copy);
        Assert.Equal(bytes, copy.ToArray());
    }

    [Fact]
    public async Task SaveAsync_GivesEachContentItsOwnKey()
    {
        var store = Store();

        var first = await store.SaveAsync(new MemoryStream([1]));
        var second = await store.SaveAsync(new MemoryStream([1]));

        Assert.NotEqual(first, second);
        Assert.Equal(2, PhysicalFiles().Count());
    }

    [Fact]
    public async Task SaveAsync_RemovesThePartialFileWhenReadingTheContentFails()
    {
        await Assert.ThrowsAsync<IOException>(() => Store().SaveAsync(new FailingStream()));

        Assert.Empty(PhysicalFiles());
    }

    [Fact]
    public async Task DeleteAsync_RemovesTheContent()
    {
        var store = Store();
        var key = await store.SaveAsync(new MemoryStream([1, 2, 3]));

        await store.DeleteAsync(key);

        Assert.Empty(PhysicalFiles());
        await Assert.ThrowsAsync<KeyNotFoundException>(() => store.OpenReadAsync(key));
    }

    [Fact]
    public async Task DeleteAsync_FailsWhenTheContentCannotBeDeletedButNotWhenItIsMissing()
    {
        await Store().DeleteAsync("ausente");
        Directory.CreateDirectory(Path.Combine(root, "carpeta"));

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Store().DeleteAsync("carpeta"));
        await Store().DeleteAsync("ausente");
    }

    [Theory]
    [InlineData("0123456789abcdef0123456789abcdef")]
    [InlineData("../fuera")]
    [InlineData("")]
    public async Task OpenReadAsync_ThrowsKeyNotFoundForAMissingOrEscapingKey(string key) =>
        await Assert.ThrowsAsync<KeyNotFoundException>(() => Store().OpenReadAsync(key));

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    public void Store_RefusesToStartWithoutRootPath(string? rootPath) =>
        Assert.Throws<InvalidOperationException>(() =>
            new DiskFileContentStore(new FileStorageOptions { RootPath = rootPath })
        );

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
    [InlineData("0")]
    [InlineData("-5")]
    [InlineData("abc")]
    public void Options_RefuseAMaxFileSizeThatIsNotAPositiveNumberNamingTheKey(string max)
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["FileStorage:RootPath"] = "x",
                    ["FileStorage:MaxFileSizeBytes"] = max,
                }
            )
            .Build();

        var ex = Assert.Throws<InvalidOperationException>(() => FileStorageOptions.From(config));

        Assert.Contains("FileStorage:MaxFileSizeBytes", ex.Message);
    }

    [Theory]
    [InlineData(true)] // raíz de unidad (C:\ o /)
    [InlineData(false)] // raíz normal con separador final
    public void ResolvePath_StaysUsableWhenTheRootEndsWithASeparator(bool driveRoot)
    {
        var rootPath = Path.GetFullPath(
            driveRoot ? Path.GetPathRoot(Path.GetTempPath())! : root + Path.DirectorySeparatorChar
        );

        var path = DiskFileContentStore.ResolvePath(rootPath, "0123456789abcdef");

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
            DiskFileContentStore.ResolvePath(rootPath, escaping)
        );
    }

    [Fact]
    public void ResolvePath_RejectsAnAbsoluteKeyOutsideTheRoot()
    {
        var outside = Path.Combine(Path.GetTempPath(), "fuera.txt");

        Assert.Throws<InvalidOperationException>(() =>
            DiskFileContentStore.ResolvePath(Path.GetFullPath(root), outside)
        );
    }

    [Fact]
    public void ResolvePath_WithADriveRoot_NeverResolvesOutsideItNorToTheRootItself()
    {
        var driveRoot = Path.GetPathRoot(Path.GetTempPath())!;

        // ".." no puede subir por encima de una raíz de unidad: el resultado sigue dentro de ella.
        Assert.Equal(
            Path.Combine(driveRoot, "fuera"),
            DiskFileContentStore.ResolvePath(driveRoot, "../fuera")
        );
        Assert.Throws<InvalidOperationException>(() =>
            DiskFileContentStore.ResolvePath(driveRoot, "a/..")
        );
    }

    private sealed class FailingStream : Stream
    {
        private bool served;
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
            if (served)
                throw new IOException("Conexión cortada.");
            served = true;
            buffer[offset] = 1;
            return 1;
        }

        public override long Seek(long offset, SeekOrigin origin) =>
            throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) =>
            throw new NotSupportedException();
    }
}
