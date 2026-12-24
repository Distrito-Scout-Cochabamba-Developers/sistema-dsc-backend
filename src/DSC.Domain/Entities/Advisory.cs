using DSC.Domain.Enums;
using DSC.Domain.Exceptions;
using DSC.Domain.Services;

namespace DSC.Domain.Entities;

/// <summary>
/// Vínculo (o solicitud) de asesoría entre un cuadernillo y un Asesor Personal de Formación,
/// con historial completo de cambios de estado.
/// </summary>
public class Advisory
{
    public long Id { get; private set; }
    public long BookletId { get; private set; }
    public long AdvisorPersonId { get; private set; }
    public AdvisoryStatus Status { get; private set; }
    public DateTime RequestedAt { get; private set; }

    public Booklet Booklet { get; private set; } = null!;
    public Person Advisor { get; private set; } = null!;
    public ICollection<AdvisoryChange> Changes { get; private set; } = [];

    private Advisory() { }

    /// <summary>Envío que el asesor puede hacer ahora, o null si no le toca ninguno o está bloqueado.</summary>
    /// <param name="leaderBranchCode">Rama actual del dirigente; el primer envío la exige.</param>
    public SubmissionSlot? NextSubmission(string? leaderBranchCode) =>
        Status == AdvisoryStatus.Accepted && Booklet.FindSubmissionBlocker(leaderBranchCode) is null
            ? Booklet.NextSubmission
            : null;

    /// <summary>Qué impide al asesor hacer el envío que le toca, o null si nada lo impide.</summary>
    /// <param name="leaderBranchCode">Rama actual del dirigente.</param>
    public SubmissionBlocker? FindSubmissionBlocker(string? leaderBranchCode) =>
        Status == AdvisoryStatus.Accepted ? Booklet.FindSubmissionBlocker(leaderBranchCode) : null;

    public static Advisory Request(Booklet booklet, long advisorPersonId, DateTime requestedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(booklet);

        if (booklet.IsClosed)
            throw new BookletClosedException();
        if (advisorPersonId <= 0)
            throw new DomainException("El Asesor Personal de Formación es obligatorio.");
        if (advisorPersonId == booklet.LeaderPersonId)
            throw new SelfAdvisoryNotAllowedException();

        var advisory = new Advisory
        {
            BookletId = booklet.Id,
            Booklet = booklet,
            AdvisorPersonId = advisorPersonId,
            Status = AdvisoryStatus.Requested,
            RequestedAt = requestedAtUtc,
        };

        booklet.AttachAdvisory(advisory);
        advisory.RecordChange(
            AdvisoryStatus.Requested,
            booklet.LeaderPersonId,
            requestedAtUtc,
            reason: null
        );
        return advisory;
    }

    /// <param name="levels">Niveles otorgados al asesor, que pudo perderlos después de la solicitud.</param>
    /// <returns>Falso si ya no es elegible: la solicitud queda cancelada y ese cambio debe guardarse.</returns>
    public bool TryAccept(
        long actorPersonId,
        IEnumerable<ScoutLeaderTrainingLevel> levels,
        DateTime acceptedAtUtc
    )
    {
        EnsureCanRespond(actorPersonId);
        if (Booklet.IsClosed)
            throw new BookletClosedException();
        if (
            !TrainingAdvisorEligibility.IsEligible(
                levels.Where(level => level.PersonId == AdvisorPersonId)
            )
        )
        {
            Status = AdvisoryStatus.Cancelled;
            RecordChange(
                AdvisoryStatus.Cancelled,
                actorPersonId,
                acceptedAtUtc,
                TrainingAdvisorEligibility.CancellationReason
            );
            return false;
        }

        Booklet.OnAdvisoryAccepted();
        Status = AdvisoryStatus.Accepted;
        RecordChange(AdvisoryStatus.Accepted, actorPersonId, acceptedAtUtc, reason: null);
        return true;
    }

    public void Reject(long actorPersonId, DateTime rejectedAtUtc)
    {
        EnsureCanRespond(actorPersonId);

        Booklet.OnAdvisoryRejected();
        Status = AdvisoryStatus.Rejected;
        RecordChange(AdvisoryStatus.Rejected, actorPersonId, rejectedAtUtc, reason: null);
    }

    public void Terminate(long actorPersonId, DateTime terminatedAtUtc, string? reason = null)
    {
        if (Booklet is null)
            throw new InvalidOperationException("El cuadernillo del vínculo no está cargado.");
        if (actorPersonId != AdvisorPersonId && actorPersonId != Booklet.LeaderPersonId)
            throw new ResourceAccessDeniedException();
        if (Status != AdvisoryStatus.Accepted)
            throw new AdvisoryNotActiveException();

        var normalizedReason = AdvisoryChange.NormalizeReason(reason);

        Booklet.OnAdvisoryTerminated();
        Status = AdvisoryStatus.Terminated;
        RecordChange(AdvisoryStatus.Terminated, actorPersonId, terminatedAtUtc, normalizedReason);
    }

    private void EnsureCanRespond(long actorPersonId)
    {
        if (actorPersonId != AdvisorPersonId)
            throw new ResourceAccessDeniedException();
        if (Status == AdvisoryStatus.Cancelled)
            throw new AdvisoryCancelledException();
        if (Status != AdvisoryStatus.Requested)
            throw new AdvisoryAlreadyRespondedException();
        if (Booklet is null)
            throw new InvalidOperationException("El cuadernillo del vínculo no está cargado.");
    }

    private void RecordChange(
        AdvisoryStatus status,
        long changedByPersonId,
        DateTime changedAtUtc,
        string? reason
    )
    {
        Changes.Add(AdvisoryChange.Create(this, status, changedByPersonId, changedAtUtc, reason));
    }
}
