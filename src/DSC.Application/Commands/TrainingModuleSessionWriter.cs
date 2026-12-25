using DSC.Application.DTOs;
using DSC.Domain.Entities;
using DSC.Domain.Enums;
using DSC.Domain.Exceptions;
using DSC.Domain.Repositories;

namespace DSC.Application.Commands;

internal static class TrainingModuleSessionWriter
{
    /// <summary>Capacidad del lugar más pequeño; null si ninguno tiene tope.</summary>
    public static int? GetCapacityLimit(IReadOnlyDictionary<long, Facility> facilities) =>
        facilities.Values.Min(facility => (int?)facility.Capacity);

    public static void EnsureCapacityFits(int? capacityLimit, int? capacity)
    {
        if (capacityLimit is int limit && (capacity is null || capacity > limit))
            throw new RequestValidationException(
                $"El cupo no puede superar la capacidad del lugar ({limit} personas)."
            );
    }

    /// <param name="currentFacilityIds">Lugares que la programación ya tenía: se conservan aunque estén desactivados.</param>
    public static async Task<Dictionary<long, Facility>> LoadFacilitiesAsync(
        ITrainingModuleSessionRepository sessionRepository,
        IEnumerable<WriteTrainingModuleScheduleDto> schedules,
        IReadOnlySet<long> currentFacilityIds,
        CancellationToken cancellationToken
    )
    {
        var facilities = new Dictionary<long, Facility>();
        foreach (var id in schedules.Select(block => block.FacilityId).OfType<long>().Distinct())
        {
            var facility =
                await sessionRepository.GetFacilityByIdAsync(id, cancellationToken)
                ?? throw new KeyNotFoundException($"No se encontró el lugar con el id '{id}'.");
            if (!facility.IsActive && !currentFacilityIds.Contains(id))
                throw new RequestValidationException(
                    $"El lugar '{facility.Name}' está desactivado. Elige otro."
                );
            facilities[id] = facility;
        }

        return facilities;
    }

    public static void ValidateBlockBasics(WriteTrainingModuleScheduleDto block)
    {
        if (block.EndTime <= block.StartTime)
            throw new RequestValidationException(
                "La hora de fin debe ser posterior a la hora de inicio."
            );

        if (
            !string.IsNullOrWhiteSpace(block.CustomLocation)
            && block.CustomLocation.Trim().Length > 200
        )
            throw new RequestValidationException(
                "Los detalles del lugar o el enlace no pueden superar los 200 caracteres."
            );

        if (ParseModality(block.Modality) == SessionModality.Virtual && block.FacilityId.HasValue)
            throw new RequestValidationException("Una sesión virtual no lleva lugar.");
    }

    public static SessionModality ParseModality(string? code) =>
        code switch
        {
            SessionModalityCodes.InPerson or SessionModalityCodes.Virtual =>
                SessionModalityCodes.ToSessionModality(code),
            _ => throw new RequestValidationException(
                "Indica la modalidad de cada sesión: IN_PERSON o VIRTUAL."
            ),
        };

    /// <summary>Disertante de la sesión o, si no lo indica, el común de la programación.</summary>
    public static Task<TrainingModuleSession.InstructorAssignmentSpec> ResolveScheduleInstructorAsync(
        ITrainingModuleSessionRepository sessionRepository,
        WriteTrainingModuleScheduleDto block,
        WriteTrainingModuleInstructorDto? common,
        IDictionary<(long? UserId, long? PersonId), User> cache,
        CancellationToken cancellationToken
    ) =>
        ResolveInstructorAsync(
            sessionRepository,
            block.Instructor
                ?? common
                ?? throw new RequestValidationException("Cada sesión necesita un disertante."),
            cache,
            cancellationToken
        );

    private static async Task<TrainingModuleSession.InstructorAssignmentSpec> ResolveInstructorAsync(
        ITrainingModuleSessionRepository sessionRepository,
        WriteTrainingModuleInstructorDto dto,
        IDictionary<(long? UserId, long? PersonId), User> cache,
        CancellationToken cancellationToken
    )
    {
        var type = ParseInstructorType(dto.Type);
        if (type == InstructorType.Internal)
        {
            if (
                !string.IsNullOrWhiteSpace(dto.ExternalName)
                || !string.IsNullOrWhiteSpace(dto.ExternalPhone)
                || !string.IsNullOrWhiteSpace(dto.ExternalInstitution)
            )
            {
                throw new RequestValidationException(
                    "Un disertante interno no debe incluir datos de disertante externo."
                );
            }

            if (!dto.UserId.HasValue && !dto.PersonId.HasValue)
            {
                throw new RequestValidationException(
                    "Debes seleccionar un dirigente con cuenta activa como disertante interno."
                );
            }

            var cacheKey = (dto.UserId, dto.PersonId);
            if (!cache.TryGetValue(cacheKey, out var user))
            {
                var loaded = await sessionRepository.GetInstructorCandidateUserAsync(
                    dto.UserId,
                    dto.PersonId,
                    cancellationToken
                );

                if (
                    loaded is null
                    || loaded.Person is null
                    || !string.Equals(
                        loaded.UserStatus?.Code,
                        "ACTIVE",
                        StringComparison.OrdinalIgnoreCase
                    )
                    || loaded.Person.FormationCondition == FormationConditionCodes.Rover
                    || (dto.UserId.HasValue && loaded.Id != dto.UserId.Value)
                    || (dto.PersonId.HasValue && loaded.PersonId != dto.PersonId.Value)
                )
                {
                    throw new RequestValidationException(
                        "El disertante interno seleccionado no existe o no tiene una cuenta activa."
                    );
                }

                cache[cacheKey] = loaded;
                user = loaded;
            }

            return new TrainingModuleSession.InstructorAssignmentSpec(
                InstructorType.Internal,
                user.PersonId,
                user.Id,
                null,
                null,
                null
            );
        }

        if (dto.UserId.HasValue || dto.PersonId.HasValue)
        {
            throw new RequestValidationException(
                "Un disertante externo no debe vincularse a una cuenta de usuario ni persona."
            );
        }

        var externalName = dto.ExternalName?.Trim();
        var externalPhone = dto.ExternalPhone?.Trim();
        var externalInstitution = string.IsNullOrWhiteSpace(dto.ExternalInstitution)
            ? null
            : dto.ExternalInstitution.Trim();

        if (string.IsNullOrWhiteSpace(externalName))
            throw new RequestValidationException(
                "El nombre del disertante externo es obligatorio."
            );

        if (externalName.Length > 150)
            throw new RequestValidationException(
                "El nombre del disertante externo no puede superar 150 caracteres."
            );

        if (string.IsNullOrWhiteSpace(externalPhone))
            throw new RequestValidationException(
                "El teléfono del disertante externo es obligatorio."
            );

        if (externalPhone.Length > 40)
            throw new RequestValidationException(
                "El teléfono del disertante externo no puede superar 40 caracteres."
            );

        if (externalInstitution is { Length: > 150 })
            throw new RequestValidationException(
                "La institución del disertante externo no puede superar 150 caracteres."
            );

        return new TrainingModuleSession.InstructorAssignmentSpec(
            InstructorType.External,
            null,
            null,
            externalName,
            externalPhone,
            externalInstitution
        );
    }

    public static TrainingModuleSession.ScheduleSyncSpec ToSpec(
        WriteTrainingModuleScheduleDto block,
        TrainingModuleSchedule? existing,
        TrainingModuleSession.InstructorAssignmentSpec instructor
    ) =>
        new(
            existing,
            block.SessionDate,
            block.StartTime,
            block.EndTime,
            block.FacilityId,
            NormalizeOptionalText(block.CustomLocation),
            block.PartNumber,
            NormalizeOptionalText(block.PartTitle),
            ParseModality(block.Modality),
            instructor
        );

    private static string? NormalizeOptionalText(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static InstructorType ParseInstructorType(string? rawType)
    {
        if (string.Equals(rawType?.Trim(), "INTERNAL", StringComparison.OrdinalIgnoreCase))
            return InstructorType.Internal;

        if (string.Equals(rawType?.Trim(), "EXTERNAL", StringComparison.OrdinalIgnoreCase))
            return InstructorType.External;

        throw new RequestValidationException("El tipo de disertante debe ser INTERNAL o EXTERNAL.");
    }
}
