namespace DSC.Application.DTOs;

/// <summary>Grupo scout activo del distrito.</summary>
public record class ScoutGroupDto(long Id, string Name);

/// <summary>Rama identificada por su código estable.</summary>
public record class BranchDto(string Code, string Name);

/// <summary>Cargo con su aclaración obligatoria.</summary>
public record class ScoutPositionDto(short Id, string Name, string Description);
