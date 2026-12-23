using DSC.Domain.Enums;
using DSC.Domain.Exceptions;
using DSC.Domain.ValueObjects;

namespace DSC.Domain.Entities;

/// <summary>
/// Registro de la práctica supervisada de un dirigente para obtener IM I-II o IM III.
/// </summary>
public class Booklet
{
    public long Id { get; private set; }
    public long LeaderPersonId { get; private set; }
    public TrainingLevelId TrainingLevelId { get; private set; }
    public BookletStatus Status { get; private set; }
    public DateTime StartedAt { get; private set; }
    public short? RejectedBranchId { get; private set; }
    public DateTime? BranchRejectedAt { get; private set; }

    public bool IsActive =>
        Status is not (BookletStatus.LevelConfirmed or BookletStatus.NotApproved);

    public bool IsClosed => !IsActive;

    public bool HasOpenAdvisory =>
        Advisories.Any(a => a.Status is AdvisoryStatus.Requested or AdvisoryStatus.Accepted);

    // Con el tercer envío aprobado el cuadernillo conserva su estado aunque cambie de asesor.
    private bool CanTakeAdvisor =>
        Status is BookletStatus.AwaitingAdvisor or BookletStatus.ThirdSubmissionApproved;

    public Person Leader { get; private set; } = null!;
    public TrainingLevel TrainingLevel { get; private set; } = null!;
    public Branch? RejectedBranch { get; private set; }
    public ICollection<Advisory> Advisories { get; private set; } = [];

    private Booklet() { }

    public static Booklet Start(
        long leaderPersonId,
        TrainingLevelId trainingLevelId,
        DateTime startedAtUtc
    )
    {
        if (leaderPersonId <= 0)
            throw new DomainException("El dirigente es obligatorio.");
        if (trainingLevelId.Value <= 0)
            throw new DomainException("El nivel de formación es obligatorio.");

        return new Booklet
        {
            LeaderPersonId = leaderPersonId,
            TrainingLevelId = trainingLevelId,
            Status = BookletStatus.AwaitingAdvisor,
            StartedAt = startedAtUtc,
        };
    }

    internal void AttachAdvisory(Advisory advisory)
    {
        if (IsClosed)
            throw new BookletClosedException();
        if (!CanTakeAdvisor || HasOpenAdvisory)
            throw new OpenAdvisoryAlreadyExistsException();

        Advisories.Add(advisory);
    }

    internal void OnAdvisoryAccepted()
    {
        if (IsClosed)
            throw new BookletClosedException();
        if (!CanTakeAdvisor)
            throw new BookletInvalidTransitionException("El cuadernillo no está esperando asesor.");

        if (Status == BookletStatus.AwaitingAdvisor)
            Status = BookletStatus.InProgress;
    }

    internal void OnAdvisoryRejected()
    {
        if (IsClosed)
            throw new BookletClosedException();
    }

    internal void OnAdvisoryTerminated()
    {
        if (IsClosed)
            throw new BookletClosedException();

        if (Status == BookletStatus.InProgress)
            Status = BookletStatus.AwaitingAdvisor;
    }

    public void ReportIncorrectBranch(short branchId, DateTime rejectedAtUtc)
    {
        if (IsClosed)
            throw new BookletClosedException();
        if (branchId <= 0)
            throw new DomainException("La rama rechazada es obligatoria.");

        RejectedBranchId = branchId;
        BranchRejectedAt = rejectedAtUtc;
    }

    public bool IsBranchUpdatePending(short? branchId) =>
        RejectedBranchId is not null && branchId == RejectedBranchId;

    public void ClearRejectedBranch()
    {
        RejectedBranchId = null;
        BranchRejectedAt = null;
    }

    public void MarkThirdSubmissionApproved()
    {
        if (IsClosed)
            throw new BookletClosedException();
        if (Status != BookletStatus.InProgress)
            throw new BookletInvalidTransitionException(
                "Solo un cuadernillo en curso puede marcar el tercer envío como aprobado."
            );

        Status = BookletStatus.ThirdSubmissionApproved;
    }

    public void ConfirmLevel()
    {
        if (IsClosed)
            throw new BookletClosedException();
        if (Status != BookletStatus.ThirdSubmissionApproved)
            throw new BookletInvalidTransitionException(
                "Solo se puede confirmar el nivel tras aprobar el tercer envío."
            );

        Status = BookletStatus.LevelConfirmed;
    }

    public void MarkNotApproved()
    {
        if (IsClosed)
            throw new BookletClosedException();

        Status = BookletStatus.NotApproved;
    }
}
