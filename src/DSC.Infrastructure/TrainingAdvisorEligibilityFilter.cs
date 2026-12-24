using DSC.Domain.Entities;
using DSC.Domain.Services;

namespace DSC.Infrastructure;

/// <summary>Traducción a SQL de <see cref="TrainingAdvisorEligibility"/>, para buscar entre todos los dirigentes.</summary>
internal static class TrainingAdvisorEligibilityFilter
{
    public static IQueryable<Person> WhereTrainingAdvisorEligible(
        this IQueryable<Person> persons
    ) =>
        TrainingAdvisorEligibility.RequiredLevelCodes.Aggregate(
            persons,
            (query, code) =>
                query.Where(person =>
                    person.ScoutLeader != null
                    && person.ScoutLeader.TrainingLevels.Any(level =>
                        level.WithdrawnAt == null && level.TrainingLevel.Code == code
                    )
                )
        );
}
