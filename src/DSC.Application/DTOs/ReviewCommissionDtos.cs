using DSC.Domain.Entities;

namespace DSC.Application.DTOs;

public sealed record ReviewCommissionMembershipChangeDto(
    string Status,
    PersonRefDto? ChangedBy,
    DateTime ChangedAt,
    string? Reason
);

public sealed record ReviewCommissionMembershipDto(
    long Id,
    PersonRefDto Person,
    string Status,
    DateTime InvitedAt,
    DateTime ExpiresAt,
    IReadOnlyList<ReviewCommissionMembershipChangeDto> Changes
);

public sealed record ReviewCommissionCandidateDto(
    long PersonId,
    string FullName,
    string? ScoutGroup
);

public sealed record InviteToReviewCommissionDto(long PersonId);

public sealed record RemoveReviewCommissionMemberDto(string? Reason);

internal static class ReviewCommissionMembershipMapping
{
    public static ReviewCommissionMembershipDto ToDto(ReviewCommissionMembership membership) =>
        new(
            membership.Id,
            PersonRefDto.From(membership.ScoutLeader.Person),
            membership.Status,
            membership.InvitedAt,
            membership.ExpiresAt,
            membership
                .Changes.Select(change => new ReviewCommissionMembershipChangeDto(
                    change.Status,
                    change.ChangedByUser is null
                        ? null
                        : PersonRefDto.From(change.ChangedByUser.Person),
                    change.ChangedAt,
                    change.Reason
                ))
                .ToArray()
        );
}
