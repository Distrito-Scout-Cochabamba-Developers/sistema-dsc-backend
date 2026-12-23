using System.Globalization;
using System.Text;
using DSC.Domain.Entities;
using DSC.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace DSC.Infrastructure;

internal static class PersonNameSearchFilter
{
    private const string Accented = "ÁÀÄÂÉÈËÊÍÌÏÎÓÒÖÔÚÙÜÛÑáàäâéèëêíìïîóòöôúùüû";
    private const string Plain = "AAAAEEEEIIIIOOOOUUUUñaaaaeeeeiiiioooouuuu";
    private const char CombiningTilde = '\u0303';

    public static IQueryable<Person> Query(ScoutDbContext db, string? search)
    {
        if (string.IsNullOrWhiteSpace(search))
            return db.Persons.AsNoTracking();

        var pattern = "%" + EscapeLike(Normalize(search.Trim())) + "%";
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
