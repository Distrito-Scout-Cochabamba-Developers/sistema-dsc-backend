using System.Globalization;
using System.Security.Cryptography;
using DSC.Domain.Entities;
using DSC.Domain.Exceptions;
using DSC.Domain.Repositories;
using Microsoft.Extensions.Logging;

namespace DSC.Application.Files;

public sealed class FileIntakeOptions
{
    public FileIntakeOptions(long maxFileSizeBytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxFileSizeBytes);
        MaxFileSizeBytes = maxFileSizeBytes;
    }

    public long MaxFileSizeBytes { get; }
}

public sealed class FileIntake(
    IFileContentStore contents,
    IFileAssetRepository files,
    IUserRepository users,
    IFilePurposeRegistry purposes,
    FileIntakeOptions options,
    ILogger<FileIntake> logger
) : IFileStorage, IFileReceiver
{
    private const int MaxNameLength = 255;

    public async Task<StoredFile> SaveAsync(
        Stream content,
        string originalName,
        string contentType,
        string purpose,
        long uploadedByUserId,
        CancellationToken cancellationToken = default
    )
    {
        var received = await ReceiveAsync(
            content,
            originalName,
            contentType,
            purpose,
            uploadedByUserId,
            cancellationToken
        );
        var asset = received.ToAsset();
        try
        {
            await files.AddAsync(asset, cancellationToken);
        }
        catch
        {
            await DeleteOrLogAsync(received.StorageKey);
            throw;
        }
        return await ToStoredFileAsync(asset, cancellationToken);
    }

    public async Task<ReceivedFile> ReceiveAsync(
        Stream content,
        string originalName,
        string contentType,
        string purpose,
        long uploadedByUserId,
        CancellationToken cancellationToken = default
    )
    {
        if (!purposes.TryGet(purpose, out var filePurpose))
            throw new InvalidFileException("El propósito del archivo no es válido.");
        var name = SanitizeName(originalName);
        var maxBytes = options.MaxFileSizeBytes;

        if (content.CanSeek && content.Length > maxBytes)
            throw new FileTooLargeException(maxBytes);

        var header = new byte[AllowedFileType.SignatureLength];
        var headerLength = await content.ReadAtLeastAsync(
            header,
            header.Length,
            throwOnEndOfStream: false,
            cancellationToken
        );
        var type = filePurpose.Validate(
            Path.GetExtension(name),
            contentType,
            header.AsSpan(0, headerLength)
        );

        using var measured = new MeasuringStream(content, header[..headerLength], maxBytes);
        var key = await contents.SaveAsync(measured, cancellationToken);
        await EnsureStructureAsync(key, type, cancellationToken);
        return new ReceivedFile(
            key,
            name,
            FilePurpose.NormalizeContentType(contentType),
            filePurpose.Code,
            measured.Size,
            measured.Hash(),
            uploadedByUserId
        );
    }

    public async Task DiscardAsync(ReceivedFile file)
    {
        try
        {
            // Si la conexión cae al confirmar, la transacción pudo haberse guardado: borrar perdería el archivo.
            if (!await files.IsRegisteredAsync(file.StorageKey, CancellationToken.None))
                await contents.DeleteAsync(file.StorageKey, CancellationToken.None);
        }
        catch (Exception ex)
        {
            // Sin poder comprobarlo es preferible un archivo huérfano que uno perdido.
            LogNotDiscarded(ex, file.StorageKey);
        }
    }

    /// <summary>
    /// Se comprueba sobre lo guardado porque el índice de un ZIP está al final y el contenido recibido puede no
    /// admitir búsqueda.
    /// </summary>
    private async Task EnsureStructureAsync(
        string key,
        AllowedFileType type,
        CancellationToken cancellationToken
    )
    {
        if (type.OoxmlMainPart is null)
            return;
        try
        {
            await using var saved = await contents.OpenReadAsync(key, cancellationToken);
            if (!type.MatchesStructure(saved))
                throw new InvalidFileException(FilePurpose.ContentMismatchMessage);
        }
        catch
        {
            await DeleteOrLogAsync(key);
            throw;
        }
    }

    /// <summary>No lanza, para no ocultar el error que llevó a borrar los bytes.</summary>
    private async Task DeleteOrLogAsync(string storageKey)
    {
        try
        {
            await contents.DeleteAsync(storageKey, CancellationToken.None);
        }
        catch (Exception ex)
        {
            LogNotDiscarded(ex, storageKey);
        }
    }

    private void LogNotDiscarded(Exception ex, string storageKey) =>
        logger.LogError(ex, "No se pudo descartar el archivo guardado {StorageKey}.", storageKey);

    public async Task<StoredFile?> FindAsync(
        long fileId,
        CancellationToken cancellationToken = default
    )
    {
        var asset = await files.FindAsync(fileId, cancellationToken);
        return asset is null ? null : await ToStoredFileAsync(asset, cancellationToken);
    }

    public async Task<FileContent> OpenReadAsync(
        long fileId,
        CancellationToken cancellationToken = default
    )
    {
        var asset =
            await files.FindAsync(fileId, cancellationToken)
            ?? throw new KeyNotFoundException(IFileStorage.FileNotFoundMessage);
        var file = await ToStoredFileAsync(asset, cancellationToken);
        var stream = await contents.OpenReadAsync(asset.StoragePath, cancellationToken);
        return new FileContent(file, stream);
    }

    private async Task<StoredFile> ToStoredFileAsync(
        FileAsset asset,
        CancellationToken cancellationToken
    ) =>
        new(
            asset.Id,
            asset.OriginalName,
            asset.MimeType,
            asset.FileSizeBytes,
            asset.Sha256Hash ?? string.Empty,
            asset.Purpose,
            asset.UploadedByUserId,
            asset.UploadedByUserId is { } userId
                ? await users.FindPersonIdAsync(userId, cancellationToken)
                : null
        );

    // Los caracteres de formato Unicode (U+202E invierte el texto, U+200B es invisible) permiten
    // disfrazar la extensión mostrada.
    private static string SanitizeName(string name)
    {
        var fileName = name.Replace('\\', '/');
        fileName = fileName[(fileName.LastIndexOf('/') + 1)..];
        fileName = string.Concat(
                fileName.Where(c =>
                    !char.IsControl(c)
                    && char.GetUnicodeCategory(c) != UnicodeCategory.Format
                    && !"<>:\"|?*".Contains(c)
                )
            )
            .Trim();

        if (fileName.Length > MaxNameLength)
        {
            var extension = Path.GetExtension(fileName);
            fileName = fileName[..(MaxNameLength - extension.Length)] + extension;
        }
        return fileName;
    }

    /// <summary>
    /// Devuelve primero la cabecera ya leída para validar la firma y luego el resto, contando y calculando el
    /// SHA-256 mientras el almacén lee; corta en cuanto se pasa del límite.
    /// </summary>
    private sealed class MeasuringStream(Stream source, byte[] header, long maxBytes) : Stream
    {
        private readonly IncrementalHash hasher = IncrementalHash.CreateHash(
            HashAlgorithmName.SHA256
        );
        private int headerPosition;

        public long Size { get; private set; }

        public string Hash() => Convert.ToHexStringLower(hasher.GetHashAndReset());

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count) =>
            Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer)
        {
            if (headerPosition < header.Length)
                return Track(CopyHeader(buffer), buffer);
            return Track(source.Read(buffer), buffer);
        }

        public override Task<int> ReadAsync(
            byte[] buffer,
            int offset,
            int count,
            CancellationToken cancellationToken
        ) => ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override async ValueTask<int> ReadAsync(
            Memory<byte> buffer,
            CancellationToken cancellationToken = default
        )
        {
            if (headerPosition < header.Length)
                return Track(CopyHeader(buffer.Span), buffer.Span);
            return Track(await source.ReadAsync(buffer, cancellationToken), buffer.Span);
        }

        private int CopyHeader(Span<byte> buffer)
        {
            var count = Math.Min(buffer.Length, header.Length - headerPosition);
            header.AsSpan(headerPosition, count).CopyTo(buffer);
            headerPosition += count;
            return count;
        }

        private int Track(int read, ReadOnlySpan<byte> buffer)
        {
            Size += read;
            if (Size > maxBytes)
                throw new FileTooLargeException(maxBytes);
            hasher.AppendData(buffer[..read]);
            return read;
        }

        public override void Flush() { }

        public override long Seek(long offset, SeekOrigin origin) =>
            throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) =>
            throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                hasher.Dispose();
            base.Dispose(disposing);
        }
    }
}
