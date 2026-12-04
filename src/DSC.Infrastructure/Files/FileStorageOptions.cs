using Microsoft.Extensions.Configuration;

namespace DSC.Infrastructure.Files;

/// <summary>Configuración sección <c>FileStorage</c>.</summary>
public sealed class FileStorageOptions
{
    public const long DefaultMaxFileSizeBytes = 50L * 1024 * 1024;

    /// <summary>
    /// <c>FileStorage:RootPath</c>. Directorio raíz de los archivos (absoluto, o relativo al directorio de
    /// trabajo del proceso). Obligatorio para usar el almacenamiento.
    /// </summary>
    public string? RootPath { get; set; }

    /// <summary><c>FileStorage:MaxFileSizeBytes</c>. Límite por archivo; 50 MB por defecto.</summary>
    public long MaxFileSizeBytes { get; set; } = DefaultMaxFileSizeBytes;

    public static FileStorageOptions From(IConfiguration configuration)
    {
        var options = new FileStorageOptions { RootPath = configuration["FileStorage:RootPath"] };
        var max = configuration["FileStorage:MaxFileSizeBytes"];
        if (!string.IsNullOrWhiteSpace(max))
        {
            options.MaxFileSizeBytes =
                long.TryParse(max, out var parsed) && parsed > 0
                    ? parsed
                    : throw new InvalidOperationException(
                        "FileStorage:MaxFileSizeBytes debe ser un número entero de bytes mayor que cero."
                    );
        }
        return options;
    }
}
