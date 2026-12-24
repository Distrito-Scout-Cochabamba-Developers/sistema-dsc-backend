using DSC.Domain.Enums;
using DSC.Domain.Exceptions;
using DSC.Domain.Services;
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
    public DateTime? ClosedAt { get; private set; }
    public long? ClosedByPersonId { get; private set; }
    public Person? ClosedBy { get; private set; }
    public string? ClosureReason { get; private set; }

    public long? ClosureAdvisorPersonId =>
        AcceptedAdvisorPersonId
        ?? Submissions
            .OrderByDescending(s => s.Number)
            .ThenByDescending(s => s.Version)
            .FirstOrDefault()
            ?.SubmittedByPersonId
        ?? Advisories
            .Where(a => a.Status == AdvisoryStatus.Terminated)
            .OrderByDescending(a => a.RequestedAt)
            .ThenByDescending(a => a.Id)
            .FirstOrDefault()
            ?.AdvisorPersonId;
    public short? RejectedBranchId { get; private set; }
    public DateTime? BranchRejectedAt { get; private set; }

    /// <summary>Rama confirmada en el primer envío; no cambia aunque el dirigente cambie de rama.</summary>
    public short? BranchId { get; private set; }
    public DateOnly? PracticeStartDate { get; private set; }
    public DateOnly? CycleEndDate { get; private set; }
    public DateOnly? SecondSubmissionDueDate { get; private set; }
    public DateOnly? ThirdSubmissionDueDate { get; private set; }

    /// <summary>Fechas clave guardadas al hacer el primer envío; null antes de él.</summary>
    public KeyDates? KeyDates =>
        PracticeStartDate is { } start
        && CycleEndDate is { } cycleEnd
        && SecondSubmissionDueDate is { } second
        && ThirdSubmissionDueDate is { } third
            ? new KeyDates(start, cycleEnd, second, third)
            : null;

    public bool IsActive =>
        Status is not (BookletStatus.LevelConfirmed or BookletStatus.NotApproved);

    public bool IsClosed => !IsActive;

    /// <summary>Puede haber envíos por revisar: ni está cerrado ni tiene el tercer envío aprobado.</summary>
    public bool NeedsReviewer => IsActive && Status != BookletStatus.ThirdSubmissionApproved;

    public bool HasOpenAdvisory =>
        Advisories.Any(a => a.Status is AdvisoryStatus.Requested or AdvisoryStatus.Accepted);

    /// <summary>Siguiente envío del proceso, o null si no hay asesor o el último sigue en revisión.</summary>
    public SubmissionSlot? NextSubmission
    {
        get
        {
            if (Status != BookletStatus.InProgress)
                return null;
            var last = Submissions.OrderBy(x => x.Number).ThenBy(x => x.Version).LastOrDefault();
            return last switch
            {
                null => new SubmissionSlot(1, 1),
                { Status: SubmissionStatus.UnderReview } => null,
                // El primer envío no se reenvía, ni siquiera observado.
                { Number: 1 } => new SubmissionSlot(2, 1),
                { Status: SubmissionStatus.Observed } => new SubmissionSlot(
                    last.Number,
                    last.Version + 1
                ),
                { Number: < SubmissionSlot.LastNumber } => new SubmissionSlot(last.Number + 1, 1),
                _ => null,
            };
        }
    }

    /// <summary>Qué impide hacer el siguiente envío, o null si nada lo impide o no sigue ninguno.</summary>
    /// <param name="leaderBranchCode">Rama actual del dirigente; solo la exige el primer envío.</param>
    public SubmissionBlocker? FindSubmissionBlocker(string? leaderBranchCode)
    {
        if (NextSubmission is not { IsFirst: true })
            return null;
        if (leaderBranchCode is null)
            return SubmissionBlocker.BranchMissing;
        return IsBranchUpdatePending(leaderBranchCode)
            ? SubmissionBlocker.BranchUpdatePending
            : null;
    }

    public Submission? SubmissionUnderReview =>
        Submissions.SingleOrDefault(x => x.Status == SubmissionStatus.UnderReview);

    /// <summary>Tercer envío aprobado; existe desde que el cuadernillo queda pendiente de confirmación.</summary>
    public Submission ApprovedThirdSubmission =>
        Submissions.Single(x =>
            x is { Number: SubmissionSlot.LastNumber, Status: SubmissionStatus.Approved }
        );

    public long? AcceptedAdvisorPersonId =>
        Advisories.SingleOrDefault(x => x.Status == AdvisoryStatus.Accepted)?.AdvisorPersonId;

    /// <summary>Asignación del revisor vigente, aunque todavía no haya respondido.</summary>
    public ReviewAssignment? CurrentReviewAssignment =>
        ReviewAssignments.SingleOrDefault(x => x.IsCurrent);

    /// <summary>Quienes rechazaron revisarlo alguna vez.</summary>
    public IReadOnlyCollection<long> RejectedByPersonIds =>
        [
            .. ReviewAssignments
                .Where(x => x.Status == ReviewAssignmentStatus.Rejected)
                .Select(x => x.ReviewerPersonId),
        ];

    /// <summary>Quienes hicieron algún envío: no lo revisan aunque ya no sean su asesor.</summary>
    public IReadOnlyCollection<long> SubmittedByPersonIds =>
        [.. Submissions.Select(x => x.SubmittedByPersonId).Distinct()];

    // Con el tercer envío aprobado el cuadernillo conserva su estado aunque cambie de asesor.
    private bool CanTakeAdvisor =>
        Status is BookletStatus.AwaitingAdvisor or BookletStatus.ThirdSubmissionApproved;

    public Person Leader { get; private set; } = null!;
    public TrainingLevel TrainingLevel { get; private set; } = null!;
    public Branch? RejectedBranch { get; private set; }
    public Branch? Branch { get; private set; }
    public ICollection<Advisory> Advisories { get; private set; } = [];
    public ICollection<Submission> Submissions { get; private set; } = [];
    public ICollection<ReviewAssignment> ReviewAssignments { get; private set; } = [];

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

    public bool IsAdvisedBy(long personId) =>
        Advisories.Any(a => a.Status == AdvisoryStatus.Accepted && a.AdvisorPersonId == personId);

    public bool IsReviewedBy(long personId) =>
        CurrentReviewAssignment?.ReviewerPersonId == personId;

    public bool CanAssignManually(long personId) =>
        personId != LeaderPersonId
        && !IsAdvisedBy(personId)
        && !IsReviewedBy(personId)
        && !SubmittedByPersonIds.Contains(personId);

    /// <summary>Un rechazo excluye de la elección del sistema, no de la que hace a mano el Responsable.</summary>
    public bool CanAssignAutomatically(long personId) =>
        CanAssignManually(personId) && !RejectedByPersonIds.Contains(personId);

    public void EnsureReassignable()
    {
        if (!NeedsReviewer || !Submissions.Any(s => s.Number == 1))
            throw new BookletNotReassignableException();
    }

    public ReviewAssignment AssignManually(
        long reviewerPersonId,
        long actorPersonId,
        DateTime assignedAtUtc,
        string reason
    )
    {
        EnsureReassignable();
        if (CurrentReviewAssignment is not null || !CanAssignManually(reviewerPersonId))
            throw new ReviewerNotEligibleException();
        var trimmed = reason?.Trim();
        if (string.IsNullOrEmpty(trimmed) || trimmed.Length > 255)
            throw new DomainException(
                "Indica el motivo de la reasignación (hasta 255 caracteres)."
            );
        var assignment = ReviewAssignment.Create(
            this,
            reviewerPersonId,
            assignedAtUtc,
            actorPersonId,
            trimmed
        );
        ReviewAssignments.Add(assignment);
        return assignment;
    }

    /// <summary>Asigna al revisor de todos los envíos, que debe aceptar o rechazar.</summary>
    public ReviewAssignment AssignReviewer(long reviewerPersonId, DateTime assignedAtUtc)
    {
        if (IsClosed)
            throw new BookletClosedException();
        if (CurrentReviewAssignment is not null)
            throw new InvalidOperationException("El cuadernillo ya tiene un revisor.");
        if (!CanAssignAutomatically(reviewerPersonId))
            throw new InvalidOperationException("Esa persona no puede revisar el cuadernillo.");

        var assignment = ReviewAssignment.Create(this, reviewerPersonId, assignedAtUtc);
        ReviewAssignments.Add(assignment);
        return assignment;
    }

    /// <summary>Retira al revisor vigente, si lo hay, para asignar a otro.</summary>
    public void ReleaseReviewer(long? actorPersonId, DateTime releasedAtUtc)
    {
        if (IsClosed)
            throw new BookletClosedException();
        CurrentReviewAssignment?.Replace(actorPersonId, releasedAtUtc);
    }

    /// <exception cref="BookletClosedException">409</exception>
    /// <exception cref="SubmissionOutOfSequenceException">409</exception>
    public void EnsureNextSubmissionIs(SubmissionSlot slot)
    {
        if (IsClosed)
            throw new BookletClosedException();
        if (NextSubmission != slot)
            throw new SubmissionOutOfSequenceException();
    }

    /// <summary>Fija la rama y las fechas clave, que quedan guardadas con el primer envío.</summary>
    public void ConfirmBranch(short currentBranchId, KeyDates keyDates)
    {
        if (BranchId is not null)
            throw new BranchAlreadyConfirmedException();
        if (IsBranchUpdatePending(currentBranchId))
            throw new BranchUpdatePendingException();

        BranchId = currentBranchId;
        PracticeStartDate = keyDates.StartDate;
        CycleEndDate = keyDates.CycleEnd;
        SecondSubmissionDueDate = keyDates.SecondSubmission;
        ThirdSubmissionDueDate = keyDates.ThirdSubmission;
        ClearRejectedBranch();
    }

    /// <param name="moduleCheck">Cotejo de los módulos presentados; obligatorio y exclusivo del tercer envío.</param>
    /// <exception cref="ResourceAccessDeniedException">403: no es su asesor con vínculo aceptado.</exception>
    public Submission Submit(
        SubmissionSlot slot,
        long advisorPersonId,
        IReadOnlyCollection<SubmissionFile> files,
        DateTime submittedAtUtc,
        ModuleCheck? moduleCheck = null
    )
    {
        if (!IsAdvisedBy(advisorPersonId))
            throw new ResourceAccessDeniedException();
        EnsureNextSubmissionIs(slot);
        if (BranchId is null)
            throw new InvalidOperationException("Falta confirmar la rama del cuadernillo.");

        var submission = Submission.Create(
            this,
            slot,
            advisorPersonId,
            files,
            submittedAtUtc,
            moduleCheck
        );
        Submissions.Add(submission);
        return submission;
    }

    /// <summary>Termina la revisión de un envío, cargado con sus archivos.</summary>
    /// <exception cref="ResourceAccessDeniedException">403: no es el revisor vigente.</exception>
    /// <exception cref="ReviewAssignmentNotAcceptedException">409</exception>
    /// <exception cref="BookletClosedException">409</exception>
    /// <exception cref="SubmissionAlreadyReviewedException">409</exception>
    public Submission FinishReview(
        long submissionId,
        long reviewerPersonId,
        SubmissionStatus result,
        IReadOnlyCollection<ObservedFile> observed,
        DateTime finishedAtUtc
    )
    {
        if (!IsReviewedBy(reviewerPersonId))
            throw new ResourceAccessDeniedException();
        if (CurrentReviewAssignment!.Status != ReviewAssignmentStatus.Accepted)
            throw new ReviewAssignmentNotAcceptedException();
        if (IsClosed)
            throw new BookletClosedException();

        var submission = Submissions.Single(x => x.Id == submissionId);
        submission.FinishReview(result, reviewerPersonId, observed, finishedAtUtc);
        if (submission is { Number: SubmissionSlot.LastNumber, Status: SubmissionStatus.Approved })
            MarkThirdSubmissionApproved();
        return submission;
    }

    /// <summary>Fecha límite del envío indicado, o null si no tiene.</summary>
    public DateOnly? DueDateOf(int submissionNumber) =>
        submissionNumber switch
        {
            2 => SecondSubmissionDueDate,
            3 => ThirdSubmissionDueDate,
            _ => null,
        };

    /// <summary>Fecha en que se hizo por primera vez el envío indicado, sin contar reenvíos.</summary>
    public DateOnly? FirstSubmittedOn(int submissionNumber) =>
        Submissions
            .Where(x => x.Number == submissionNumber)
            .OrderBy(x => x.Version)
            .FirstOrDefault()
            ?.SubmittedOn;

    public void ReportIncorrectBranch(short branchId, DateTime rejectedAtUtc)
    {
        if (IsClosed)
            throw new BookletClosedException();
        if (branchId <= 0)
            throw new DomainException("La rama rechazada es obligatoria.");
        if (BranchId is not null)
            throw new BranchAlreadyConfirmedException();

        RejectedBranchId = branchId;
        BranchRejectedAt = rejectedAtUtc;
    }

    public bool IsBranchUpdatePending(short? branchId) =>
        RejectedBranchId is not null && branchId == RejectedBranchId;

    /// <summary>Igual que con el identificador; exige <see cref="RejectedBranch"/> cargada.</summary>
    public bool IsBranchUpdatePending(string? branchCode) =>
        RejectedBranch is { } rejected && rejected.Code == branchCode;

    public void ClearRejectedBranch()
    {
        RejectedBranchId = null;
        BranchRejectedAt = null;
    }

    public void MarkThirdSubmissionApproved()
    {
        if (IsClosed)
            throw new BookletClosedException();
        // El vínculo puede terminar con el tercer envío en revisión.
        if (Status is not (BookletStatus.InProgress or BookletStatus.AwaitingAdvisor))
            throw new BookletInvalidTransitionException(
                "Solo un cuadernillo en curso puede marcar el tercer envío como aprobado."
            );

        Status = BookletStatus.ThirdSubmissionApproved;
    }

    public void ConfirmLevel(long actorPersonId, DateTime closedAtUtc)
    {
        if (IsClosed)
            throw new BookletClosedException();
        if (Status != BookletStatus.ThirdSubmissionApproved)
            throw new BookletInvalidTransitionException(
                "Solo se puede confirmar el nivel tras aprobar el tercer envío."
            );

        Close(BookletStatus.LevelConfirmed, actorPersonId, closedAtUtc, null);
    }

    public void MarkNotApproved(long actorPersonId, DateTime closedAtUtc, string reason)
    {
        if (IsClosed)
            throw new BookletClosedException();

        var trimmed = reason?.Trim();
        if (string.IsNullOrEmpty(trimmed) || trimmed.Length > 500)
            throw new DomainException("Indica el motivo del cierre (hasta 500 caracteres).");
        ReleaseReviewer(actorPersonId, closedAtUtc);
        Close(BookletStatus.NotApproved, actorPersonId, closedAtUtc, trimmed);
    }

    private void Close(
        BookletStatus status,
        long actorPersonId,
        DateTime closedAtUtc,
        string? reason
    )
    {
        ClosedByPersonId = actorPersonId;
        ClosedAt = closedAtUtc;
        ClosureReason = reason;
        Status = status;
    }
}
