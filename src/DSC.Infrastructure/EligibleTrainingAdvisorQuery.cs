using System.Globalization;
using System.Text;
using DSC.Application.DTOs;
using DSC.Application.Interfaces;
using DSC.Domain.Services;
using DSC.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace DSC.Infrastructure;

public sealed class EligibleTrainingAdvisorQuery(ScoutDbContext db) : IEligibleTrainingAdvisorQuery
{
    private const string Accented = "ÁÀÄÂÉÈËÊÍÌÏÎÓÒÖÔÚÙÜÛÑáàäâéèëêíìïîóòöôúùüû";
    private const string Plain = "AAAAEEEEIIIIOOOOUUUUñaaaaeeeeiiiioooouuuu";
    private const char CombiningTilde = '\u0303';

    public async Task<IReadOnlyList<EligibleTrainingAdvisorDto>> ListAsync(
        long excludePersonId,
        string? search,
        CancellationToken cancellationToken = default
    )
    {
        var people = string.IsNullOrWhiteSpace(search)
            ? db.Persons.AsNoTracking()
            : FilterByName(search.Trim());

        var rows = await people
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

    private IQueryable<Domain.Entities.Person> FilterByName(string term)
    {
        var pattern = "%" + EscapeLike(Normalize(term)) + "%";
        return db
            .Persons.FromSql(
                $"""
                SELECT * FROM person
                WHERE lower(translate(concat_ws(' ', first_name, middle_name, first_last_name, second_last_name), {Accented}, {Plain}))
                      LIKE {pattern} ESCAPE '\'
                """
            )
            .AsNoTracking();
    }

    private static string Normalize(string value)
    {
        var decomposed = value.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        var previous = ' ';
        foreach (var character in decomposed)
        {
            var isEnyeTilde = character == CombiningTilde && char.ToLowerInvariant(previous) == 'n';
            if (
                isEnyeTilde
                || CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark
            )
                builder.Append(character);
            previous = character;
        }
        return builder.ToString().Normalize(NormalizationForm.FormC).ToLowerInvariant();
    }

    private static string EscapeLike(string value) =>
        value.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_");
}
