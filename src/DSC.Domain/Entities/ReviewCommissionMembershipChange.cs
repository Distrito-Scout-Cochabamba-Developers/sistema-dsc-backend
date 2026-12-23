namespace DSC.Domain.Entities;

/// <summary>Cambio de estado de una membresía. Sin usuario cuando la invitación venció sola.</summary>
public class ReviewCommissionMembershipChange
{
    public long Id { get; private set; }
    public long MembershipId { get; private set; }
    public string Status { get; private set; } = null!;
    public long? ChangedByUserId { get; private set; }
    public DateTime ChangedAt { get; private set; }
    public string? Reason { get; private set; }

    public User? ChangedByUser { get; private set; }

    private ReviewCommissionMembershipChange() { }

    internal ReviewCommissionMembershipChange(
        string status,
        long? changedByUserId,
        DateTime changedAtUtc,
        string? reason
    )
    {
        Status = status;
        ChangedByUserId = changedByUserId;
        ChangedAt = changedAtUtc;
        Reason = reason;
    }
}
