using System.Globalization;
using System.Security.Cryptography;
using DSC.Application.Files;
using DSC.Domain.Entities;
using DSC.Domain.Exceptions;
using DSC.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace DSC.Infrastructure.Files;

/// <summary>
/// El nombre físico es un GUID, nunca el nombre original, para que este no pueda elegir la ruta.
/// </summary>
public sealed class DiskFileStorage : IFileStorage
{
    private const int MaxNameLength = 255;
    private const int BufferSize = 81920;

    private readonly ScoutDbContext db;
    private readonly IFilePurposeRegistry purposes;
    private readonly long maxFileSizeBytes;
    private readonly string root;

    public DiskFileStorage(
        ScoutDbContext db,
        IFilePurposeRegistry purposes,
        FileStorageOptions options
    )
    {
        if (string.IsNullOrWhiteSpace(options.RootPath))
            throw new InvalidOperationException("Falta la configuración FileStorage:RootPath.");
        if (options.MaxFileSizeBytes <= 0)
            throw new InvalidOperationException(
                "FileStorage:MaxFileSizeBytes debe ser mayor que cero."
            );
        this.db = db;
        this.purposes = purposes;
        maxFileSizeBytes = options.MaxFileSizeBytes;
        root = Path.GetFullPath(options.RootPath);
    }

    public async Task<StoredFile> SaveAsync(
        Stream content,
        string originalName,
        string contentType,
        string purpose,
        long uploadedByUserId,
        CancellationToken cancellationToken = default
    )
    {
        var filePurpose = purposes.Get(purpose);
        var name = SanitizeName(originalName);

        if (content.CanSeek && content.Length > maxFileSizeBytes)
            throw new FileTooLargeException(maxFileSizeBytes);

        var header = new byte[AllowedFileType.SignatureLength];
        var headerLength = await content.ReadAtLeastAsync(
            header,
            header.Length,
            throwOnEndOfStream: false,
            cancellationToken
        );
        var normalizedContentType = filePurpose.Validate(
            Path.GetExtension(name),
            contentType,
            header.AsSpan(0, headerLength)
        );

        var key = Guid.NewGuid().ToString("N");
        var physicalPath = ResolvePath(key);
        Directory.CreateDirectory(root);

        long size;
        string hash;
        try
        {
            (size, hash) = await WriteAsync(
                content,
                header.AsMemory(0, headerLength),
                physicalPath,
                cancellationToken
            );

            var asset = new FileAsset
            {
                OriginalName = name,
                StoragePath = key,
                MimeType = normalizedContentType,
                Purpose = filePurpose.Code,
                FileSizeBytes = size,
                Sha256Hash = hash,
                UploadedByUserId = uploadedByUserId,
            };
            db.Files.Add(asset);
            await db.SaveChangesAsync(cancellationToken);
            return await ToStoredFileAsync(asset, cancellationToken);
        }
        catch
        {
            TryDelete(physicalPath);
            throw;
        }
    }

    public async Task<StoredFile?> FindAsync(
        long fileId,
        CancellationToken cancellationToken = default
    )
    {
        var asset = await FindAssetAsync(fileId, cancellationToken);
        return asset is null ? null : await ToStoredFileAsync(asset, cancellationToken);
    }

    public async Task<FileContent> OpenReadAsync(
        long fileId,
        CancellationToken cancellationToken = default
    )
    {
        var asset =
            await FindAssetAsync(fileId, cancellationToken)
            ?? throw new KeyNotFoundException(IFileStorage.FileNotFoundMessage);
        var file = await ToStoredFileAsync(asset, cancellationToken);
        try
        {
            var stream = new FileStream(
                ResolvePath(asset.StoragePath),
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                BufferSize,
                FileOptions.Asynchronous | FileOptions.SequentialScan
            );
            return new FileContent(file, stream);
        }
        catch (Exception ex)
            when (ex
                    is FileNotFoundException
                        or DirectoryNotFoundException
                        or InvalidOperationException
            )
        {
            throw new KeyNotFoundException(IFileStorage.FileNotFoundMessage);
        }
    }

    private Task<FileAsset?> FindAssetAsync(long fileId, CancellationToken cancellationToken) =>
        db.Files.AsNoTracking().FirstOrDefaultAsync(f => f.Id == fileId, cancellationToken);

    private async Task<(long Size, string Hash)> WriteAsync(
        Stream content,
        ReadOnlyMemory<byte> alreadyRead,
        string physicalPath,
        CancellationToken cancellationToken
    )
    {
        using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        await using var output = new FileStream(
            physicalPath,
            FileMode.CreateNew,
            FileAccess.Write,
            FileShare.None,
            BufferSize,
            FileOptions.Asynchronous
        );

        long size = 0;
        async Task Append(ReadOnlyMemory<byte> chunk)
        {
            size += chunk.Length;
            if (size > maxFileSizeBytes)
                throw new FileTooLargeException(maxFileSizeBytes);
            hasher.AppendData(chunk.Span);
            await output.WriteAsync(chunk, cancellationToken);
        }

        await Append(alreadyRead);
        var buffer = new byte[BufferSize];
        int read;
        while ((read = await content.ReadAsync(buffer, cancellationToken)) > 0)
            await Append(buffer.AsMemory(0, read));

        await output.FlushAsync(cancellationToken);
        return (size, Convert.ToHexStringLower(hasher.GetHashAndReset()));
    }

    private string ResolvePath(string key) => ResolvePath(root, key);

    internal static string ResolvePath(string root, string key)
    {
        var path = Path.GetFullPath(Path.Combine(root, key));

        // Comparar con la ruta relativa (y no con "raíz + separador") sigue siendo válido si la raíz es una
        // raíz de unidad ("C:\" o "/") o termina en separador, y no confunde "/datos" con "/datos-otro".
        var relative = Path.GetRelativePath(root, path);
        if (
            relative == "."
            || relative == ".."
            || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            || Path.IsPathRooted(relative)
        )
            throw new InvalidOperationException("La ruta de almacenamiento sale de la raíz.");
        return path;
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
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
                ? await db
                    .Users.Where(u => u.Id == userId)
                    .Select(u => (long?)u.PersonId)
                    .FirstOrDefaultAsync(cancellationToken)
                : null
        );

    // Los caracteres de formato Unicode (U+202E invierte el texto, U+200B es invisible) permiten
    // disfrazar la extensión mostrada.
    internal static string SanitizeName(string name)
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
}
