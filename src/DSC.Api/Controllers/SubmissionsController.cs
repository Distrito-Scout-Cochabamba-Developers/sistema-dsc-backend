using DSC.Api.Conventions;
using DSC.Application.Commands;
using DSC.Application.DTOs;
using DSC.Application.Queries;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DSC.Api.Controllers;

/// <summary>Formulario multipart de un envío.</summary>
public sealed class MakeSubmissionForm
{
    /// <summary>Número del envío que se espera hacer (<c>nextSubmission.number</c>).</summary>
    public int? ExpectedNumber { get; init; }

    /// <summary>Versión que se espera hacer (<c>nextSubmission.version</c>).</summary>
    public int? ExpectedVersion { get; init; }

    /// <summary>Código de la rama actual confirmada; solo en el primer envío.</summary>
    public string? ConfirmedBranchCode { get; init; }

    /// <summary>Cuadernillo en PDF. Obligatorio.</summary>
    public IFormFile? Booklet { get; init; }

    /// <summary>Ciclo de programa en Excel. Obligatorio.</summary>
    public IFormFile? ProgramCycle { get; init; }

    /// <summary>Anexos en PDF o Word.</summary>
    public List<IFormFile>? Attachments { get; init; }

    /// <summary>Módulos que se presentan, repetido por cada uno; solo en el tercer envío.</summary>
    public List<long>? PresentedModuleIds { get; init; }

    public MakeSubmissionRequest ToRequest() =>
        new(
            ExpectedNumber,
            ExpectedVersion,
            ConfirmedBranchCode,
            Booklet is null ? null : UploadOf(Booklet),
            ProgramCycle is null ? null : UploadOf(ProgramCycle),
            (Attachments ?? []).Select(UploadOf).ToArray(),
            PresentedModuleIds ?? []
        );

    private static SubmissionUpload UploadOf(IFormFile file) =>
        new(file.FileName, file.ContentType, file.OpenReadStream);
}

[ApiController]
[Authorize]
[Tags(OpenApiTags.Booklets)]
[Route("v1/booklets/{id:long}")]
public class SubmissionsController(
    MakeSubmissionCommandHandler makeHandler,
    ReportIncorrectBranchCommandHandler incorrectBranchHandler,
    WithdrawIncorrectBranchCommandHandler withdrawIncorrectBranchHandler,
    ListSubmissionsQueryHandler listHandler,
    GetPresentableModulesQueryHandler presentableModulesHandler
) : ControllerBase
{
    [HttpGet("submissions")]
    [EndpointSummary("Lista los envíos de un cuadernillo")]
    [EndpointDescription(
        "Todas las versiones con sus archivos, observaciones y revisión, por número y versión. Para quien puede ver el cuadernillo."
    )]
    [ProducesResponseType(typeof(IReadOnlyList<SubmissionDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<SubmissionDto>>> List(
        [FromRoute] long id,
        CancellationToken cancellationToken
    )
    {
        Response.Headers.CacheControl = "no-store";
        return Ok(await listHandler.HandleAsync(id, cancellationToken));
    }

    [HttpGet("presentable-modules")]
    [EndpointSummary("Lista los módulos presentables de un cuadernillo")]
    [EndpointDescription(
        "Los del dirigente para el nivel del cuadernillo, a la fecha de hoy en Bolivia, y su cotejo con el requisito del nivel. "
            + "`requirement` y `meetsRequirement` son null si el nivel no tiene requisito. "
            + "Solo el asesor con vínculo aceptado, DISTRICT_TRAINING_MANAGER o ADULT_RESOURCES_COORDINATOR."
    )]
    [ProducesResponseType(typeof(ModuleCheckDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ModuleCheckDto>> ListPresentableModules(
        [FromRoute] long id,
        CancellationToken cancellationToken
    )
    {
        Response.Headers.CacheControl = "no-store";
        return Ok(await presentableModulesHandler.HandleAsync(id, cancellationToken));
    }

    [HttpPost("submissions")]
    [Consumes("multipart/form-data")]
    [ServiceFilter(typeof(MultiFileUploadLimitsFilter))]
    [EndpointSummary("Hace el siguiente envío de un cuadernillo")]
    [EndpointDescription(
        "Solo el asesor con vínculo aceptado. `expectedNumber` y `expectedVersion` deben ser los de `nextSubmission`. "
            + "El primer envío exige `confirmedBranchCode`, fija la rama y calcula las fechas clave. "
            + "El tercero guarda el cotejo de `presentedModuleIds` con el requisito del nivel, que no bloquea el envío. "
            + "400 si falta un archivo o su tipo no es válido, o si un módulo está repetido o no es presentable; 409 si no es el siguiente envío, el dirigente no tiene rama actual, "
            + "la rama confirmada no es la actual o falta que la actualice; 413 si un archivo supera `FileStorage:MaxFileSizeBytes`."
    )]
    [ProducesResponseType(typeof(SubmissionDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status413PayloadTooLarge)]
    public async Task<ActionResult<SubmissionDto>> Make(
        [FromRoute] long id,
        [FromForm] MakeSubmissionForm form,
        CancellationToken cancellationToken
    )
    {
        var submission = await makeHandler.HandleAsync(id, form.ToRequest(), cancellationToken);
        return StatusCode(StatusCodes.Status201Created, submission);
    }

    [HttpPost("incorrect-branch")]
    [EndpointSummary("Indica que la rama actual del dirigente no es correcta")]
    [EndpointDescription(
        "Solo el asesor con vínculo aceptado, antes del primer envío. Avisa al dirigente y bloquea el envío hasta que cambie "
            + "su rama actual o el asesor lo retire. Repetirlo sobre la misma rama no vuelve a avisar. "
            + "`branchCode` es la rama que vio el asesor: 409 si la rama actual ya es otra."
    )]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ReportIncorrectBranch(
        [FromRoute] long id,
        [FromBody] ReportIncorrectBranchRequest request,
        CancellationToken cancellationToken
    )
    {
        await incorrectBranchHandler.HandleAsync(id, request, cancellationToken);
        return NoContent();
    }

    [HttpDelete("incorrect-branch")]
    [EndpointSummary("Retira el aviso de rama incorrecta")]
    [EndpointDescription(
        "Solo el asesor con vínculo aceptado, aunque el aviso sea de un asesor anterior. Vuelve a permitir el primer envío "
            + "con la rama actual. Sin aviso también responde 204."
    )]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> WithdrawIncorrectBranch(
        [FromRoute] long id,
        CancellationToken cancellationToken
    )
    {
        await withdrawIncorrectBranchHandler.HandleAsync(id, cancellationToken);
        return NoContent();
    }
}
