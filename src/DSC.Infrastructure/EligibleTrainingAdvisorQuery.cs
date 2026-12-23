using DSC.Application.DTOs;
using DSC.Application.Interfaces;
using DSC.Domain.Services;
using DSC.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace DSC.Infrastructure;

public sealed class EligibleTrainingAdvisorQuery(ScoutDbContext db) : IEligibleTrainingAdvisorQuery
{
    public async Task<IReadOnlyList<EligibleTrainingAdvisorDto>> ListAsync(
        long excludePersonId,
        string? search,
        CancellationToken cancellationToken = default
    )
    {
        var rows = await PersonNameSearchFilter
            .Query(db, search)
            .Where(person =>
                person.Id != excludePersonId
                && person.ScoutLeader != null
                && person.ScoutLeader.TrainingLevels.Any(level =>
                    level.WithdrawnAt == null
                    && level.TrainingLevel.Code
                        == TrainingAdvisorEligibility.PersonalTrainingAdvisorLevelCode
                )
                && person.ScoutLeader.TrainingLevels.Any(level =>
                    level.WithdrawnAt == null
                    && level.TrainingLevel.Code == TrainingAdvisorEligibility.WoodBadgeIIILevelCode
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

        return rows.Select(row => new EligibleTrainingAdvisorDto(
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
