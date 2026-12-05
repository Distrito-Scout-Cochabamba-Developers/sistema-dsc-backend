using DSC.Domain.Exceptions;

namespace DSC.Domain.Entities;

/// <summary>
/// Registro del historial de rama de un dirigente: grupo scout, rama y cargo entre una fecha de inicio y
/// una fecha de fin opcional (sin fin = vigente). Solo puede haber un registro principal vigente por persona;
/// su rama es la rama actual del dirigente.
/// </summary>
public class ScoutAffiliation
{
    public long Id { get; set; }
    public long PersonId { get; set; }
    public long ScoutGroupId { get; set; }
    public short BranchId { get; set; }
    public short ScoutPositionId { get; set; }
    public DateOnly ValidFrom { get; set; }
    public DateOnly? ValidUntil { get; set; }
    public bool IsPrimary { get; set; } = true;

    public bool IsCurrent => ValidUntil is null;

    // Navegación
    public Person Person { get; set; } = null!;
    public ScoutGroup ScoutGroup { get; set; } = null!;
    public Branch Branch { get; set; } = null!;
    public ScoutPosition ScoutPosition { get; set; } = null!;

    /// <param name="today">Fecha actual en Bolivia.</param>
    /// <param name="personHistory">Registros existentes de la misma persona.</param>
    public static ScoutAffiliation Register(
        long personId,
        long scoutGroupId,
        short branchId,
        short scoutPositionId,
        DateOnly startDate,
        DateOnly? endDate,
        bool isPrimary,
        DateOnly today,
        IEnumerable<ScoutAffiliation> personHistory
    )
    {
        var record = new ScoutAffiliation { PersonId = personId };
        record.Correct(
            scoutGroupId,
            branchId,
            scoutPositionId,
            startDate,
            endDate,
            isPrimary,
            today,
            personHistory
        );
        return record;
    }

    /// <param name="today">Fecha actual en Bolivia.</param>
    /// <param name="personHistory">Registros existentes de la misma persona; puede incluir este.</param>
    public void Correct(
        long scoutGroupId,
        short branchId,
        short scoutPositionId,
        DateOnly startDate,
        DateOnly? endDate,
        bool isPrimary,
        DateOnly today,
        IEnumerable<ScoutAffiliation> personHistory
    )
    {
        EnsureValidDates(startDate, endDate, today);
        if (
            isPrimary
            && endDate is null
            && personHistory.Any(other =>
                !ReferenceEquals(other, this)
                && (Id == 0 || other.Id != Id)
                && other.IsPrimary
                && other.IsCurrent
            )
        )
            throw new CurrentPrimaryBranchExistsException();

        ScoutGroupId = scoutGroupId;
        BranchId = branchId;
        ScoutPositionId = scoutPositionId;
        ValidFrom = startDate;
        ValidUntil = endDate;
        IsPrimary = isPrimary;
    }

    /// <param name="today">Fecha actual en Bolivia.</param>
    public void Close(DateOnly endDate, DateOnly today)
    {
        if (!IsCurrent)
            throw new BranchRecordAlreadyClosedException();
        EnsureValidDates(ValidFrom, endDate, today);
        ValidUntil = endDate;
    }

    private static void EnsureValidDates(DateOnly startDate, DateOnly? endDate, DateOnly today)
    {
        if (startDate > today)
            throw new InvalidBranchRecordDatesException("La fecha de inicio no puede ser futura.");
        if (endDate > today)
            throw new InvalidBranchRecordDatesException("La fecha de fin no puede ser futura.");
        if (endDate < startDate)
            throw new InvalidBranchRecordDatesException(
                "La fecha de fin no puede ser anterior a la fecha de inicio."
            );
    }
}
