using DSC.Domain.Entities;
using DSC.Domain.Enums;

namespace DSC.Application.DTOs;

/// <summary>Archivo recibido en la petición; el contenido se abre solo si el envío es posible.</summary>
public sealed record SubmissionUpload(string Name, string ContentType, Func<Stream> OpenContent);

/// <param name="ConfirmedBranchCode">Solo se exige en el primer envío.</param>
/// <param name="PresentedModuleIds">Solo se admiten en el tercer envío; puede estar vacío.</param>
public sealed record MakeSubmissionRequest(
    int? ExpectedNumber,
    int? ExpectedVersion,
    string? ConfirmedBranchCode,
    SubmissionUpload? Booklet,
    SubmissionUpload? ProgramCycle,
    IReadOnlyList<SubmissionUpload> Attachments,
    IReadOnlyList<long> PresentedModuleIds
);

/// <param name="Result"><c>OBSERVED</c> o <c>APPROVED</c>; el primer envío solo admite el primero.</param>
/// <param name="Observations">Una por archivo como máximo; obligatoria al menos una si es observado.</param>
public sealed record ReviewSubmissionRequest(
    string? Result,
    IReadOnlyList<FileObservationRequest?>? Observations
);

public sealed record FileObservationRequest(long SubmissionFileId, string? Text);

/// <param name="FileId">Identificador para descargarlo con <c>GET /files/{fileId}</c>.</param>
public record class SubmissionFileDto(
    long Id,
    long FileId,
    string Kind,
    string Name,
    long SizeBytes,
    string? Observation
);

public record class SubmissionReviewDto(string Result, PersonRefDto Reviewer, DateTime FinishedAt);

/// <param name="IsLate">Se hizo después de su fecha límite; el primer envío no tiene.</param>
/// <param name="ModuleCheck">Módulos presentados y su cotejo al enviar; solo en el tercer envío.</param>
public record class SubmissionDto(
    long Id,
    long BookletId,
    int Number,
    int Version,
    string Status,
    DateTime SubmittedAt,
    PersonRefDto SubmittedBy,
    bool IsLate,
    IReadOnlyList<SubmissionFileDto> Files,
    SubmissionReviewDto? Review,
    ModuleCheckDto? ModuleCheck
)
{
    public static SubmissionDto From(Submission submission) =>
        new(
            submission.Id,
            submission.BookletId,
            submission.Number,
            submission.Version,
            submission.Status.ToCode(),
            submission.SubmittedAt,
            PersonRefDto.From(submission.SubmittedBy),
            submission.SubmittedOn > submission.Booklet.DueDateOf(submission.Number),
            submission
                .Files.OrderBy(file => file.Kind)
                .ThenBy(file => file.Id)
                .Select(file => new SubmissionFileDto(
                    file.Id,
                    file.FileId,
                    file.Kind.ToCode(),
                    file.File.OriginalName,
                    file.File.FileSizeBytes,
                    file.Observation?.Text
                ))
                .ToArray(),
            submission.Review is { } review
                ? new SubmissionReviewDto(
                    submission.Status.ToCode(),
                    PersonRefDto.From(review.Reviewer),
                    review.FinishedAt
                )
                : null,
            submission.ModuleCheck is { } check
                ? ModuleCheckDto.From(submission.Booklet.TrainingLevel.Code, check)
                : null
        );
}
