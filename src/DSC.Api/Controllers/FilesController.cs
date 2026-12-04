using DSC.Api.Conventions;
using DSC.Application.Commands;
using DSC.Application.DTOs;
using DSC.Application.Files;
using DSC.Application.Queries;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DSC.Api.Controllers;

/// <summary>Formulario multipart de la subida de un archivo.</summary>
public sealed class UploadFileRequest
{
    /// <summary>Archivo a subir (campo <c>file</c>).</summary>
    public required IFormFile File { get; init; }

    /// <summary>Código del propósito del archivo (campo <c>purpose</c>), en MAYÚSCULAS.</summary>
    public required string Purpose { get; init; }
}

[ApiController]
[Authorize]
[Tags(OpenApiTags.Files)]
[Route("v1/files")]
public class FilesController(
    UploadFileCommandHandler uploadHandler,
    DownloadFileQueryHandler downloadHandler
) : ControllerBase
{
    [HttpPost]
    [Consumes("multipart/form-data")]
    [ServiceFilter(typeof(FileUploadLimitsFilter))]
    [EndpointSummary("Sube un archivo")]
    [EndpointDescription(
        "Requiere JWT. Multipart con los campos `file` (el archivo) y `purpose` (código del propósito, p. ej. el que define cada historia). "
            + "Valida extensión, Content-Type y firma binaria contra la lista blanca del propósito. Devuelve 201 con el id del archivo y `Location` hacia su descarga. "
            + "400 si el propósito no existe o el tipo/contenido no es válido; 413 si supera `FileStorage:MaxFileSizeBytes` (50 MB por defecto)."
    )]
    [ProducesResponseType(typeof(UploadedFileDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status413PayloadTooLarge)]
    public async Task<ActionResult<UploadedFileDto>> Upload(
        [FromForm] UploadFileRequest request,
        CancellationToken cancellationToken
    )
    {
        await using var content = request.File.OpenReadStream();
        var stored = await uploadHandler.HandleAsync(
            content,
            request.File.FileName,
            request.File.ContentType,
            request.Purpose,
            cancellationToken
        );
        var dto = new UploadedFileDto(
            stored.Id,
            stored.OriginalName,
            stored.ContentType,
            stored.SizeBytes
        );
        return Created($"/api/v1/files/{stored.Id}", dto);
    }

    [HttpGet("{id:long}")]
    [EndpointSummary("Descarga un archivo")]
    [EndpointDescription(
        "Requiere JWT. Aplica la regla de acceso del propósito del archivo (por defecto, quien lo subió o un rol privilegiado). "
            + "Devuelve el contenido con `Content-Disposition: attachment` (nombre original saneado y codificado) y el Content-Type guardado. "
            + "403 (`urn:dsc:authorization:forbidden`) si la regla lo niega; 404 si el archivo no existe."
    )]
    [ProducesResponseType(typeof(FileResult), StatusCodes.Status200OK, "application/octet-stream")]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Download(
        [FromRoute] long id,
        CancellationToken cancellationToken
    )
    {
        var opened = await downloadHandler.HandleAsync(id, cancellationToken);
        // FileStreamResult libera el stream al terminar la respuesta.
        Response.Headers.XContentTypeOptions = "nosniff";
        return File(opened.Content, opened.File.ContentType, opened.File.OriginalName);
    }
}
