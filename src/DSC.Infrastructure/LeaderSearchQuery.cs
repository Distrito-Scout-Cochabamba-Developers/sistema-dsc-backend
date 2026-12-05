using System.Globalization;
using System.Text;
using DSC.Application.DTOs;
using DSC.Application.Interfaces;
using DSC.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace DSC.Infrastructure;

public sealed class LeaderSearchQuery(ScoutDbContext db) : ILeaderSearchQuery
{
    private const string Accented = "ÁÀÄÂÉÈËÊÍÌÏÎÓÒÖÔÚÙÜÛÑáàäâéèëêíìïîóòöôúùüûñ";
    private const string Plain = "AAAAEEEEIIIIOOOOUUUUNaaaaeeeeiiiioooouuuun";

    public async Task<IReadOnlyList<LeaderSearchResultDto>> SearchAsync(
        string term,
        int limit,
        CancellationToken cancellationToken = default
    )
    {
        var ciPrefix = EscapeLike(term) + "%";
        var namePattern = "%" + EscapeLike(Normalize(term)) + "%";
        var rows = await db
            .Persons.FromSql(
                $"""
                SELECT * FROM person
                WHERE id_card LIKE {ciPrefix} ESCAPE '\'
                   OR lower(translate(concat_ws(' ', first_name, middle_name, first_last_name, second_last_name), {Accented}, {Plain}))
                      LIKE {namePattern} ESCAPE '\'
                """
            )
            .AsNoTracking()
            .Where(person => person.ScoutLeader != null)
            .OrderBy(person => person.FirstLastName)
            .ThenBy(person => person.SecondLastName)
            .ThenBy(person => person.FirstName)
            .ThenBy(person => person.Id)
            .Take(limit)
            .Select(person => new
            {
                person.Id,
                person.FirstName,
                person.MiddleName,
                person.FirstLastName,
                person.SecondLastName,
                person.IdCard,
                GroupName = person
                    .Affiliations.Where(a => a.IsPrimary && a.ValidUntil == null)
                    .Select(a => a.ScoutGroup.Name)
                    .FirstOrDefault(),
            })
            .ToListAsync(cancellationToken);

        return rows.Select(row => new LeaderSearchResultDto(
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
                row.IdCard,
                row.GroupName
            ))
            .ToArray();
    }

    private static string Normalize(string value)
    {
        var decomposed = value.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var character in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)
                builder.Append(character);
        }
        return builder.ToString().Normalize(NormalizationForm.FormC).ToLowerInvariant();
    }

    private static string EscapeLike(string value) =>
        value.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_");
}
