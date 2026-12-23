using DSC.Application.Files;

namespace DSC.Infrastructure.Files;

/// <summary>
/// El nombre físico es un GUID, nunca el nombre original, para que este no pueda elegir la ruta.
/// </summary>
public sealed class DiskFileContentStore : IFileContentStore
{
    private const int BufferSize = 81920;

    private readonly string root;

    public DiskFileContentStore(FileStorageOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.RootPath))
            throw new InvalidOperationException("Falta la configuración FileStorage:RootPath.");
        root = Path.GetFullPath(options.RootPath);
    }

    public async Task<string> SaveAsync(
        Stream content,
        CancellationToken cancellationToken = default
    )
    {
        var key = Guid.NewGuid().ToString("N");
        var path = ResolvePath(root, key);
        Directory.CreateDirectory(root);
        try
        {
            await using var output = new FileStream(
                path,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                BufferSize,
                FileOptions.Asynchronous
            );
            await content.CopyToAsync(output, BufferSize, cancellationToken);
            await output.FlushAsync(cancellationToken);
        }
        catch
        {
            TryDelete(path);
            throw;
        }
        return key;
    }

    public Task<Stream> OpenReadAsync(string key, CancellationToken cancellationToken = default)
    {
        try
        {
            return Task.FromResult<Stream>(
                new FileStream(
                    ResolvePath(root, key),
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.Read,
                    BufferSize,
                    FileOptions.Asynchronous | FileOptions.SequentialScan
                )
            );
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

    public Task DeleteAsync(string key, CancellationToken cancellationToken = default)
    {
        try
        {
            File.Delete(ResolvePath(root, key));
        }
        catch (DirectoryNotFoundException) { }
        return Task.CompletedTask;
    }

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
}
