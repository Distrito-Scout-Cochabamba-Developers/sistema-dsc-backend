namespace DSC.Application.ReviewCommission;

public sealed record ReviewCommissionOptions
{
    public const int DefaultInvitationValidityDays = 7;

    public int InvitationValidityDays { get; init; } = DefaultInvitationValidityDays;

    public TimeSpan InvitationValidity => TimeSpan.FromDays(InvitationValidityDays);
}
