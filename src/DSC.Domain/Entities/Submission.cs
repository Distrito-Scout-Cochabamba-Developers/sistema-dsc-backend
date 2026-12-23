using DSC.Domain.Enums;
using DSC.Domain.Exceptions;
using DSC.Domain.Services;

namespace DSC.Domain.Entities;

/// <summary>Número y versión de un envío dentro de su cuadernillo.</summary>
public readonly record struct SubmissionSlot(int Number, int Version)
{
    public const int LastNumber = 3;

    public bool IsFirst => Number == 1;
    public bool IsLast => Number == LastNumber;
}

/// <summary>Entrega de un cuadernillo a revisión que hace su Asesor Personal de Formación.</summary>
public class Submission
{
    public long Id { get; private set; }
    public long BookletId { get; private set; }
    public int Number { get; private set; }
    public int Version { get; private set; }
    public SubmissionStatus Status { get; private set; }
    public DateTime SubmittedAt { get; private set; }
    public long SubmittedByPersonId { get; private set; }

    public DateOnly SubmittedOn => SubmittedAt.ToBoliviaDate();

    public Booklet Booklet { get; private set; } = null!;
    public Person SubmittedBy { get; private set; } = null!;
    public ICollection<SubmissionFile> Files { get; private set; } = [];
    public SubmissionReview? Review { get; private set; }

    /// <summary>Módulos presentados y su cotejo; solo en el tercer envío.</summary>
    public SubmissionModuleCheck? ModuleCheck { get; private set; }

    private Submission() { }

    /// <exception cref="MissingSubmissionFileException">Falta el cuadernillo o el ciclo de programa.</exception>
    internal static Submission Create(
        Booklet booklet,
        SubmissionSlot slot,
        long submittedByPersonId,
        IReadOnlyCollection<SubmissionFile> files,
        DateTime submittedAtUtc,
        ModuleCheck? moduleCheck
    )
    {
        if (slot.IsLast != moduleCheck is not null)
            throw new InvalidOperationException("El cotejo de módulos es solo del tercer envío.");
        EnsureSingle(files, SubmissionFileKind.Booklet);
        EnsureSingle(files, SubmissionFileKind.ProgramCycle);
        return new Submission
        {
            BookletId = booklet.Id,
            Booklet = booklet,
            Number = slot.Number,
            Version = slot.Version,
            Status = SubmissionStatus.UnderReview,
            SubmittedAt = submittedAtUtc,
            SubmittedByPersonId = submittedByPersonId,
            Files = [.. files],
            ModuleCheck = moduleCheck is null ? null : SubmissionModuleCheck.From(moduleCheck),
        };
    }

    /// <summary>Pasó el plazo de revisión sin terminarla. El último día del plazo aún no está vencida.</summary>
    public bool IsReviewOverdue(DateOnly today, int reviewDays) =>
        Status == SubmissionStatus.UnderReview && SubmittedOn.AddDays(reviewDays) < today;

    internal void FinishReview(
        SubmissionStatus result,
        long reviewerPersonId,
        IReadOnlyCollection<ObservedFile> observed,
        DateTime finishedAtUtc
    )
    {
        if (Status != SubmissionStatus.UnderReview)
            throw new SubmissionAlreadyReviewedException();
        if (result == SubmissionStatus.UnderReview)
            throw new DomainException("Una revisión termina como observada o aprobada.");
        if (Number == 1 && result == SubmissionStatus.Approved)
            throw new FirstSubmissionCannotBeApprovedException();
        if (result == SubmissionStatus.Observed && observed.Count == 0)
            throw new ObservationRequiredException();

        Review = SubmissionReview.Create(this, reviewerPersonId, observed, finishedAtUtc);
        Status = result;
    }

    private static void EnsureSingle(
        IReadOnlyCollection<SubmissionFile> files,
        SubmissionFileKind kind
    )
    {
        var count = files.Count(file => file.Kind == kind);
        if (count == 0)
            throw MissingSubmissionFileException.For(kind);
        if (count > 1)
            throw new DomainException($"Un envío admite un solo archivo {kind.ToCode()}.");
    }
}

/// <summary>Archivo de un envío, con su tipo.</summary>
public class SubmissionFile
{
    public long Id { get; private set; }
    public long SubmissionId { get; private set; }
    public long FileId { get; private set; }
    public SubmissionFileKind Kind { get; private set; }

    public Submission Submission { get; private set; } = null!;
    public FileAsset File { get; private set; } = null!;
    public FileObservation? Observation { get; private set; }

    private SubmissionFile() { }

    /// <param name="file">Archivo aún sin registrar: se guarda junto con el envío.</param>
    public static SubmissionFile Create(SubmissionFileKind kind, FileAsset file) =>
        new() { Kind = kind, File = file };
}
