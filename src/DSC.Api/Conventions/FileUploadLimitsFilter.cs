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

    public void OnResourceExecuting(ResourceExecutingContext context)
    {
        var limit = options.MaxFileSizeBytes + MultipartOverheadBytes;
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
