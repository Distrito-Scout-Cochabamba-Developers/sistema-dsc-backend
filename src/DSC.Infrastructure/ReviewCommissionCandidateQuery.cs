using DSC.Application.DTOs;
using DSC.Application.Interfaces;
using DSC.Domain.Entities;
using DSC.Domain.Services;
using DSC.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace DSC.Infrastructure;

public sealed class ReviewCommissionCandidateQuery(ScoutDbContext db)
    : IReviewCommissionCandidateQuery
{
    public async Task<IReadOnlyList<ReviewCommissionCandidateDto>> ListAsync(
        string? search,
        DateTime nowUtc,
        CancellationToken cancellationToken = default
    )
    {
        var rows = await PersonNameSearchFilter
            .Query(db, search)
            .Where(person =>
                person.ScoutLeader != null
                && person.ScoutLeader.TrainingLevels.Any(level =>
                    level.WithdrawnAt == null
                    && level.TrainingLevel.Code
                        == TrainingAdvisorEligibility.PersonalTrainingAdvisorLevelCode
                )
                && person.ScoutLeader.TrainingLevels.Any(level =>
                    level.WithdrawnAt == null
                    && level.TrainingLevel.Code == TrainingAdvisorEligibility.WoodBadgeIIILevelCode
                )
                && !db.ReviewCommissionMemberships.Any(membership =>
                    membership.PersonId == person.Id
                    && (
                        membership.Status == ReviewCommissionMembershipStatus.Accepted
                        || (
                            membership.Status == ReviewCommissionMembershipStatus.Pending
                            && membership.ExpiresAt > nowUtc
                        )
                    )
                )
            )
            .OrderBy(person => person.FirstLastName)
            .ThenBy(person => person.SecondLastName)
            .ThenBy(person => person.FirstName)
            .ThenBy(person => person.MiddleName)
            .ThenBy(person => person.Id)
            .Select(person => new
            {
                person.Id,
                person.FirstName,
                person.MiddleName,
                person.FirstLastName,
                person.SecondLastName,
                ScoutGroup = person
                    .Affiliations.Where(a => a.IsPrimary && a.ValidUntil == null)
                    .Select(a => a.ScoutGroup.Name)
                    .FirstOrDefault(),
            })
            .ToListAsync(cancellationToken);

        return rows.Select(row => new ReviewCommissionCandidateDto(
                row.Id,
                string.Join(
                    " ",
                    new[]
                    {
                        row.FirstName,
                        row.MiddleName,
                        row.FirstLastName,
                        row.SecondLastName,
                    }.Where(part => !string.IsNullOrWhiteSpace(part))
                ),
                row.ScoutGroup
            ))
            .ToArray();
    }
}
