using DSC.Domain.Enums;
using DSC.Domain.Exceptions;

namespace DSC.Domain.Entities;

/// <summary>
/// Revisión terminada de un envío. Su resultado es el estado del envío. Guarda a quien la hizo, que puede dejar
/// de ser el revisor del cuadernillo.
/// </summary>
public class SubmissionReview
{
    public long Id { get; private set; }
    public long SubmissionId { get; private set; }
    public long ReviewerPersonId { get; private set; }
    public DateTime FinishedAt { get; private set; }

    public Person Reviewer { get; private set; } = null!;
    public ICollection<FileObservation> Observations { get; private set; } = [];

    private SubmissionReview() { }

    internal static SubmissionReview Create(
        Submission submission,
        long reviewerPersonId,
        IReadOnlyCollection<ObservedFile> observed,
        DateTime finishedAtUtc
    )
    {
        var fileIds = submission.Files.Select(x => x.Id).ToHashSet();
        var observations = new List<FileObservation>();
        foreach (var (fileId, text) in observed)
        {
            // Remove también descarta un archivo repetido.
            if (!fileIds.Remove(fileId))
                throw new InvalidObservationException(
                    "Cada observación debe ser de un archivo distinto de este envío."
                );
            observations.Add(FileObservation.Create(submission.Id, fileId, text));
        }
        return new SubmissionReview
        {
            SubmissionId = submission.Id,
            ReviewerPersonId = reviewerPersonId,
            FinishedAt = finishedAtUtc,
            Observations = observations,
        };
    }
}

/// <summary>Archivo de un envío con lo que el revisor observó sobre él.</summary>
public readonly record struct ObservedFile(long SubmissionFileId, string? Text);

/// <summary>Observación de texto sobre un archivo de un envío.</summary>
public class FileObservation
{
    public const int TextMaxLength = 4000;

    public long Id { get; private set; }
    public long ReviewId { get; private set; }

    /// <summary>Envío común a la revisión y al archivo; las claves compuestas impiden mezclar envíos.</summary>
    public long SubmissionId { get; private set; }
    public long SubmissionFileId { get; private set; }
    public string Text { get; private set; } = null!;

    private FileObservation() { }

    internal static FileObservation Create(long submissionId, long submissionFileId, string? text)
    {
        var trimmed = text?.Trim();
        if (string.IsNullOrEmpty(trimmed))
            throw new InvalidObservationException("Escribe el texto de cada observación.");
        if (trimmed.Length > TextMaxLength)
            throw new InvalidObservationException(
                $"Una observación admite hasta {TextMaxLength} caracteres."
            );
        return new()
        {
            SubmissionId = submissionId,
            SubmissionFileId = submissionFileId,
            Text = trimmed,
        };
    }
}
