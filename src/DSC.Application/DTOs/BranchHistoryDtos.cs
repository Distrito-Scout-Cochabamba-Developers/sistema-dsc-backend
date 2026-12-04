using DSC.Domain.Entities;

namespace DSC.Application.DTOs;

/// <summary>Historial de rama del dirigente autenticado y su rama actual.</summary>
public record class BranchHistoryDto(
    BranchDto? CurrentBranch,
    IReadOnlyList<BranchRecordDto> Records
)
{
    /// <summary>Vigentes primero, luego por fecha de inicio descendente.</summary>
    public static BranchHistoryDto From(IEnumerable<ScoutAffiliation> records)
    {
        var ordered = records
            .OrderByDescending(record => record.IsCurrent)
            .ThenByDescending(record => record.ValidFrom)
            .ThenByDescending(record => record.Id)
            .ToArray();
        var primary = ordered.FirstOrDefault(record => record.IsPrimary && record.IsCurrent);
        return new BranchHistoryDto(
            primary is null ? null : new BranchDto(primary.Branch.Code, primary.Branch.Name),
            ordered.Select(BranchRecordDto.From).ToArray()
        );
    }
}

/// <summary>Registro del historial de rama.</summary>
public record class BranchRecordDto(
    long Id,
    long ScoutGroupId,
    string ScoutGroupName,
    string BranchCode,
    string BranchName,
    short PositionId,
    string PositionName,
    DateOnly StartDate,
    DateOnly? EndDate,
    bool IsPrimary,
    bool IsCurrent
)
{
    public static BranchRecordDto From(ScoutAffiliation record) =>
        new(
            record.Id,
            record.ScoutGroupId,
            record.ScoutGroup.Name,
            record.Branch.Code,
            record.Branch.Name,
            record.ScoutPositionId,
            record.ScoutPosition.Name,
            record.ValidFrom,
            record.ValidUntil,
            record.IsPrimary,
            record.IsCurrent
        );
}

/// <summary>Alta o corrección de un registro propio; todos los campos salvo la fecha de fin son obligatorios.</summary>
public record class WriteBranchRecordDto(
    long? ScoutGroupId,
    string? BranchCode,
    short? PositionId,
    DateOnly? StartDate,
    DateOnly? EndDate,
    bool? IsPrimary
);

/// <summary>Cierre de un registro vigente.</summary>
public record class CloseBranchRecordDto(DateOnly? EndDate);
