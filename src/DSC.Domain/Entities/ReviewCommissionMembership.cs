using DSC.Domain.Exceptions;
using DSC.Domain.Services;

namespace DSC.Domain.Entities;

/// <summary>
/// Invitación de un dirigente a la Comisión Revisora y, si la acepta, su membresía. Cada nueva invitación es
/// otro registro; solo puede haber uno abierto (pendiente o aceptado) por persona.
/// </summary>
public class ReviewCommissionMembership
{
    public const int ReasonMaxLength = 255;

    private readonly List<ReviewCommissionMembershipChange> changes = [];

    public long Id { get; private set; }
    public long PersonId { get; private set; }
    public string Status { get; private set; } = null!;
    public DateTime InvitedAt { get; private set; }
    public DateTime ExpiresAt { get; private set; }

    public bool IsMember => Status == ReviewCommissionMembershipStatus.Accepted;

    /// <summary>Historial en orden cronológico, desde la invitación.</summary>
    public IReadOnlyCollection<ReviewCommissionMembershipChange> Changes => changes;

    public ScoutLeader ScoutLeader { get; private set; } = null!;

    private ReviewCommissionMembership() { }

    /// <param name="levels">Niveles otorgados al dirigente.</param>
    /// <param name="personHistory">Membresías existentes de la misma persona; las pendientes ya vencidas se cierran.</param>
    public static ReviewCommissionMembership Invite(
        long personId,
        IEnumerable<ScoutLeaderTrainingLevel> levels,
        IEnumerable<ReviewCommissionMembership> personHistory,
        long invitedByUserId,
        DateTime nowUtc,
        TimeSpan validity
    )
    {
        if (
            !TrainingAdvisorEligibility.IsEligible(
                levels.Where(level => level.PersonId == personId)
            )
        )
            throw new ReviewCommissionInviteeNotEligibleException();
        foreach (var previous in personHistory)
        {
            previous.TryExpire(nowUtc);
            if (previous.IsMember || previous.Status == ReviewCommissionMembershipStatus.Pending)
                throw new AlreadyInReviewCommissionException();
        }

        var membership = new ReviewCommissionMembership
        {
            PersonId = personId,
            InvitedAt = nowUtc,
            ExpiresAt = nowUtc + validity,
        };
        membership.ChangeTo(ReviewCommissionMembershipStatus.Pending, invitedByUserId, nowUtc);
        return membership;
    }

    /// <param name="levels">Niveles otorgados al dirigente, que pudo perderlos después de la invitación.</param>
    /// <returns>Falso si ya no es elegible: la invitación queda cancelada y ese cambio debe guardarse.</returns>
    public bool TryAccept(
        long respondingPersonId,
        long respondingUserId,
        IEnumerable<ScoutLeaderTrainingLevel> levels,
        DateTime nowUtc
    )
    {
        EnsureCanRespond(respondingPersonId, nowUtc);
        if (
            !TrainingAdvisorEligibility.IsEligible(
                levels.Where(level => level.PersonId == PersonId)
            )
        )
        {
            ChangeTo(
                ReviewCommissionMembershipStatus.Cancelled,
                respondingUserId,
                nowUtc,
                TrainingAdvisorEligibility.CancellationReason
            );
            return false;
        }

        ChangeTo(ReviewCommissionMembershipStatus.Accepted, respondingUserId, nowUtc);
        return true;
    }

    public void Reject(long respondingPersonId, long respondingUserId, DateTime nowUtc)
    {
        EnsureCanRespond(respondingPersonId, nowUtc);
        ChangeTo(ReviewCommissionMembershipStatus.Rejected, respondingUserId, nowUtc);
    }

    /// <returns>Verdadero si la invitación seguía pendiente y su plazo ya terminó.</returns>
    public bool TryExpire(DateTime nowUtc)
    {
        if (Status != ReviewCommissionMembershipStatus.Pending || nowUtc < ExpiresAt)
            return false;
        ChangeTo(ReviewCommissionMembershipStatus.Expired, null, nowUtc);
        return true;
    }

    public void Remove(long removedByUserId, string? reason, DateTime nowUtc)
    {
        if (!IsMember)
            throw new NotAReviewCommissionMemberException();
        var trimmedReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        if (trimmedReason?.Length > ReasonMaxLength)
            throw new RequestValidationException(
                $"El motivo admite hasta {ReasonMaxLength} caracteres."
            );
        ChangeTo(ReviewCommissionMembershipStatus.Removed, removedByUserId, nowUtc, trimmedReason);
    }

    private void EnsureCanRespond(long respondingPersonId, DateTime nowUtc)
    {
        if (respondingPersonId != PersonId)
            throw new ResourceAccessDeniedException();
        if (Status == ReviewCommissionMembershipStatus.Expired)
            throw new ReviewCommissionInvitationExpiredException();
        if (Status == ReviewCommissionMembershipStatus.Cancelled)
            throw new ReviewCommissionInvitationCancelledException();
        if (Status != ReviewCommissionMembershipStatus.Pending)
            throw new ReviewCommissionInvitationAlreadyAnsweredException();
        if (nowUtc >= ExpiresAt)
            throw new ReviewCommissionInvitationExpiredException();
    }

    private void ChangeTo(string status, long? userId, DateTime nowUtc, string? reason = null)
    {
        Status = status;
        changes.Add(new ReviewCommissionMembershipChange(status, userId, nowUtc, reason));
    }
}
