using DSC.Domain.Enums;
using DSC.Domain.Exceptions;

namespace DSC.Domain.Entities;

/// <summary>
/// Asignación de un miembro de la Comisión Revisora como revisor de un cuadernillo, para todos sus envíos.
/// Cada reasignación es otro registro; solo puede haber una vigente (pendiente o aceptada) por cuadernillo.
/// </summary>
public class ReviewAssignment
{
    private readonly List<ReviewAssignmentChange> changes = [];

    public long Id { get; private set; }
    public long BookletId { get; private set; }
    public long ReviewerPersonId { get; private set; }
    public ReviewAssignmentStatus Status { get; private set; }
    public DateTime AssignedAt { get; private set; }

    public bool IsCurrent =>
        Status is ReviewAssignmentStatus.Pending or ReviewAssignmentStatus.Accepted;

    /// <summary>Historial en orden cronológico, desde la asignación.</summary>
    public IReadOnlyCollection<ReviewAssignmentChange> Changes => changes;

    public Booklet Booklet { get; private set; } = null!;
    public Person Reviewer { get; private set; } = null!;

    private ReviewAssignment() { }

    internal static ReviewAssignment Create(
        Booklet booklet,
        long reviewerPersonId,
        DateTime assignedAtUtc,
        long? actorPersonId = null,
        string? reason = null
    )
    {
        var assignment = new ReviewAssignment
        {
            BookletId = booklet.Id,
            Booklet = booklet,
            ReviewerPersonId = reviewerPersonId,
            AssignedAt = assignedAtUtc,
        };
        assignment.ChangeTo(ReviewAssignmentStatus.Pending, actorPersonId, assignedAtUtc, reason);
        return assignment;
    }

    /// <exception cref="ResourceAccessDeniedException">403: no es el revisor asignado.</exception>
    /// <exception cref="ReviewAssignmentAlreadyAnsweredException">409</exception>
    /// <exception cref="BookletClosedException">409</exception>
    public void Accept(long actorPersonId, DateTime acceptedAtUtc)
    {
        EnsureCanAnswer(actorPersonId);
        ChangeTo(ReviewAssignmentStatus.Accepted, actorPersonId, acceptedAtUtc);
    }

    /// <inheritdoc cref="Accept"/>
    public void Reject(long actorPersonId, DateTime rejectedAtUtc)
    {
        EnsureCanAnswer(actorPersonId);
        ChangeTo(ReviewAssignmentStatus.Rejected, actorPersonId, rejectedAtUtc);
    }

    internal void Replace(long? actorPersonId, DateTime replacedAtUtc) =>
        ChangeTo(ReviewAssignmentStatus.Replaced, actorPersonId, replacedAtUtc);

    private void EnsureCanAnswer(long actorPersonId)
    {
        if (actorPersonId != ReviewerPersonId)
            throw new ResourceAccessDeniedException();
        if (Booklet.IsClosed)
            throw new BookletClosedException();
        if (Status != ReviewAssignmentStatus.Pending)
            throw new ReviewAssignmentAlreadyAnsweredException();
    }

    private void ChangeTo(
        ReviewAssignmentStatus status,
        long? personId,
        DateTime atUtc,
        string? reason = null
    )
    {
        Status = status;
        changes.Add(new ReviewAssignmentChange(status, personId, atUtc, reason));
    }
}

/// <summary>Cambio de estado de una asignación. Sin persona cuando lo hizo el sistema.</summary>
public class ReviewAssignmentChange
{
    public long Id { get; private set; }
    public long AssignmentId { get; private set; }
    public ReviewAssignmentStatus Status { get; private set; }
    public long? ChangedByPersonId { get; private set; }
    public DateTime ChangedAt { get; private set; }
    public string? Reason { get; private set; }

    private ReviewAssignmentChange() { }

    internal ReviewAssignmentChange(
        ReviewAssignmentStatus status,
        long? changedByPersonId,
        DateTime changedAtUtc,
        string? reason
    )
    {
        Status = status;
        ChangedByPersonId = changedByPersonId;
        ChangedAt = changedAtUtc;
        Reason = reason;
    }
}
