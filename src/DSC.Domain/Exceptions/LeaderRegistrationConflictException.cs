namespace DSC.Domain.Exceptions;

/// <summary>Motivo por el que una persona no admite el alta de dirigente solicitada.</summary>
public enum LeaderRegistrationConflictReason
{
    AccountExists,
    NoRoverParticipation,
    PromotionRequired,
}

/// <summary>La persona no es elegible para la promoción o el alta de dirigente solicitada.</summary>
public sealed class LeaderRegistrationConflictException(LeaderRegistrationConflictReason reason)
    : Exception
{
    public LeaderRegistrationConflictReason Reason { get; } = reason;
}
