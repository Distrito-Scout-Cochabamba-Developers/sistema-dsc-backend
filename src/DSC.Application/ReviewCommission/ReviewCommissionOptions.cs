namespace DSC.Application.ReviewCommission;

public sealed record ReviewCommissionOptions
{
    public const int DefaultInvitationValidityDays = 7;

    public const int DefaultReviewDays = 14;

    public int InvitationValidityDays { get; init; } = DefaultInvitationValidityDays;

    /// <summary>Días para revisar un envío; después se alerta, sin bloquear.</summary>
    public int ReviewDays { get; init; } = DefaultReviewDays;

    public TimeSpan InvitationValidity => TimeSpan.FromDays(InvitationValidityDays);
}
