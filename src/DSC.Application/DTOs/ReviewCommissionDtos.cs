using DSC.Domain.Entities;

namespace DSC.Application.DTOs;

public sealed record PersonSummaryDto(long PersonId, string FullName);

public sealed record ReviewCommissionMembershipChangeDto(
    string Status,
    PersonSummaryDto? ChangedBy,
    DateTime ChangedAt,
    string? Reason
);

public sealed record ReviewCommissionMembershipDto(
    long Id,
    PersonSummaryDto Person,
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

internal static class ReviewCommissionMembershipMapping
{
    public static ReviewCommissionMembershipDto ToDto(ReviewCommissionMembership membership) =>
        new(
            membership.Id,
            ToPerson(membership.ScoutLeader.Person),
            membership.Status,
            membership.InvitedAt,
            membership.ExpiresAt,
            membership
                .Changes.Select(change => new ReviewCommissionMembershipChangeDto(
                    change.Status,
                    change.ChangedByUser is null ? null : ToPerson(change.ChangedByUser.Person),
                    change.ChangedAt,
                    change.Reason
                ))
                .ToArray()
        );

    private static PersonSummaryDto ToPerson(Person person) => new(person.Id, person.FullName);
}
