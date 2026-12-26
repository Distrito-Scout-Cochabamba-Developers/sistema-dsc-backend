namespace DSC.Application.DTOs;

/// <summary>
/// Disertante asignado a una sesión del calendario (interno con cuenta o externo sin cuenta).
/// </summary>
public record class CalendarSessionInstructorDto(
    string Type,
    string FullName,
    string? Phone,
    string? Institution,
    long? PersonId,
    long? UserId,
    short? PartNumber = null
);

public record class CalendarTrainingLineDto(string Code, string Name);

public record class CalendarTrainingLevelDto(string Code, string Name);

public record class CalendarScheduleDto(DateTimeOffset StartsAt, DateTimeOffset EndsAt);

/// <summary>
/// Programación para el calendario. Fecha/hora salen de <c>training_module_schedule</c>
/// (sesiones no canceladas). <c>isEnrollmentOpen</c> aplica el mismo criterio que la inscripción y
/// <c>canCancelEnrollment</c> el de cancelar la propia. <c>isInstructor</c>: la persona dicta alguna sesión y no puede inscribirse. <c>moduleCode</c> es el id del módulo en texto
/// (el catálogo de módulos ya no tiene código).
/// </summary>
public record class CalendarSessionDto(
    long Id,
    string ModuleCode,
    string ModuleName,
    string ModuleTypeCode,
    string ModuleTypeName,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    string? Location,
    string Status,
    int? Capacity,
    int EnrolledCount,
    int? RemainingSeats,
    bool IsEnrolled,
    bool IsEnrollmentOpen,
    bool CanCancelEnrollment,
    bool IsInstructor,
    IReadOnlyList<CalendarTrainingLineDto> Lines,
    IReadOnlyList<CalendarTrainingLevelDto> MandatoryLevels,
    IReadOnlyList<CalendarScheduleDto> Schedules,
    CalendarSessionInstructorDto? Instructor = null,
    IReadOnlyList<CalendarSessionInstructorDto>? Instructors = null
);

/// <summary>Respuesta 201 de inscripción digital.</summary>
public record class CalendarEnrollmentDto(long EnrollmentId, CalendarSessionDto Session);
