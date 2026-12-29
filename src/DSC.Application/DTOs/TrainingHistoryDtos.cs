namespace DSC.Application.DTOs;

/// <summary>Programaciones anteriores a la promoción, con la asistencia de cada inscripción.</summary>
public record TrainingHistoryDto(IReadOnlyList<RoverProgrammingDto> RoverProgrammings);

public record RoverProgrammingDto(
    long ProgrammingId,
    string ModuleName,
    DateOnly? Date,
    bool? Present
);
