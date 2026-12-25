using System.Globalization;
using System.Text;

namespace DSC.Domain.Entities;

/// <summary>Lugar: espacio físico registrado donde se realizan sesiones presenciales.</summary>
public class Facility
{
    public const int MaxNameLength = 150;

    private string name = string.Empty;

    public long Id { get; set; }

    public string Name
    {
        get => name;
        set
        {
            name = value;
            NormalizedName = NormalizeName(value);
        }
    }

    /// <summary>Nombre sin mayúsculas ni tildes; impide registrar dos veces el mismo lugar.</summary>
    public string NormalizedName { get; private set; } = string.Empty;

    /// <summary>Personas que caben; limita el cupo de las programaciones. Null si no hay tope.</summary>
    public short? Capacity { get; set; }

    /// <summary>Un lugar desactivado no se ofrece al programar, pero conserva su historial.</summary>
    public bool IsActive { get; set; } = true;

    // Navegación
    public ICollection<ScoutGroup> ScoutGroups { get; set; } = [];
    public ICollection<TrainingModuleSchedule> Schedules { get; set; } = [];

    public static string NormalizeName(string value)
    {
        var words = value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var letters = string.Join(' ', words)
            .Normalize(NormalizationForm.FormD)
            .Where(letter =>
                CharUnicodeInfo.GetUnicodeCategory(letter) != UnicodeCategory.NonSpacingMark
            );
        return string.Concat(letters).Normalize(NormalizationForm.FormC).ToLowerInvariant();
    }
}
