using DSC.Infrastructure.Files;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.WebUtilities;

namespace DSC.Api.Conventions;

/// <summary>
/// Sube los límites de cuerpo de la petición de subida hasta <c>FileStorage:MaxFileSizeBytes</c> más un margen
/// para las cabeceras multipart. Sin esto, Kestrel (30 MB por defecto) y <c>FormOptions</c> (128 MB) cortarían
/// la subida antes de que nuestra validación de tamaño produzca el 413 con Problem Details. Se aplica con
/// <c>[ServiceFilter(typeof(FileUploadLimitsFilter))]</c>, solo en las acciones de subida.
/// </summary>
public sealed class FileUploadLimitsFilter(FileStorageOptions options) : IResourceFilter
{
    /// <summary>Margen sobre el límite por archivo para fronteras y campos del formulario multipart.</summary>
    public const long MultipartOverheadBytes = 1024 * 1024;

    public void OnResourceExecuting(ResourceExecutingContext context) =>
        Apply(context, options.MaxFileSizeBytes + MultipartOverheadBytes, options.MaxFileSizeBytes);

    internal static void Apply(ResourceExecutingContext context, long limit, long maxFileSizeBytes)
    {
        // Al leer el formulario, MVC convertiría el corte del servidor en un 400.
        if (context.HttpContext.Request.ContentLength > limit)
            throw new UploadTooLargeException(maxFileSizeBytes);

        var features = context.HttpContext.Features;

        if (features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } bodySize)
            bodySize.MaxRequestBodySize = limit;

        if (features.Get<IFormFeature>() is not { Form: not null })
            features.Set<IFormFeature>(
                new FormFeature(
                    context.HttpContext.Request,
                    new FormOptions { MultipartBodyLengthLimit = limit }
                )
            );
    }

    public void OnResourceExecuted(ResourceExecutedContext context) { }
}

/// <summary>413 de una petición de subida completa; su mensaje indica también el límite por archivo.</summary>
public sealed class UploadTooLargeException(long maxFileSizeBytes)
    : BadHttpRequestException(
        "La petición supera el tamaño máximo permitido. "
            + $"Cada archivo puede pesar hasta {maxFileSizeBytes / (1024 * 1024)} MB.",
        StatusCodes.Status413PayloadTooLarge
    );

/// <summary>
/// Límites de una petición con varios archivos: el tope por archivo lo comprueba la recepción de cada uno; aquí
/// solo se acota el cuerpo completo.
/// </summary>
public sealed class MultiFileUploadLimitsFilter(FileStorageOptions options) : IResourceFilter
{
    /// <summary>El cuerpo admite hasta esta cantidad de archivos del tamaño máximo.</summary>
    public const int MaxFullSizeFiles = 12;

    public void OnResourceExecuting(ResourceExecutingContext context) =>
        FileUploadLimitsFilter.Apply(
            context,
            options.MaxFileSizeBytes * MaxFullSizeFiles
                + FileUploadLimitsFilter.MultipartOverheadBytes,
            options.MaxFileSizeBytes
        );

    public void OnResourceExecuted(ResourceExecutedContext context) { }
}
