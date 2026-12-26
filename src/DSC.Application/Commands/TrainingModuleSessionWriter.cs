using DSC.Application.DTOs;
using DSC.Domain.Entities;
using DSC.Domain.Enums;
using DSC.Domain.Exceptions;
using DSC.Domain.Repositories;

namespace DSC.Application.Commands;

internal static class TrainingModuleSessionWriter
{
    /// <summary>Los lugares solicitados que existen; el dominio decide si pueden usarse.</summary>
    public static async Task<Dictionary<long, Facility>> LoadFacilitiesAsync(
        ITrainingModuleSessionRepository sessionRepository,
        IEnumerable<ScheduleDetails?> schedules,
        CancellationToken cancellationToken
    )
    {
        var facilities = new Dictionary<long, Facility>();
        foreach (
            var id in schedules.Select(details => details?.FacilityId).OfType<long>().Distinct()
        )
            if (await sessionRepository.GetFacilityByIdAsync(id, cancellationToken) is { } facility)
                facilities[id] = facility;
        return facilities;
    }

    /// <summary>Un bloque null se conserva: el dominio lo rechaza en su turno.</summary>
    public static ScheduleDetails? ToDetails(WriteTrainingModuleScheduleDto? block) =>
        block is null
            ? null
            : new(
                block.Id,
                block.SessionDate,
                block.StartTime,
                block.EndTime,
                block.FacilityId,
                NormalizeOptionalText(block.CustomLocation),
                block.PartNumber,
                NormalizeOptionalText(block.PartTitle),
                block.Modality is SessionModalityCodes.InPerson or SessionModalityCodes.Virtual
                    ? SessionModalityCodes.ToSessionModality(block.Modality)
                    : null
            );

    public static async Task<
        List<TrainingModuleSession.InstructorAssignmentSpec>
    > ResolveInstructorsAsync(
        ITrainingModuleSessionRepository sessionRepository,
        IReadOnlyList<WriteTrainingModuleScheduleDto> schedules,
        WriteTrainingModuleInstructorDto? common,
        CancellationToken cancellationToken
    )
    {
        var cache = new Dictionary<(long? UserId, long? PersonId), User>();
        var instructors = new List<TrainingModuleSession.InstructorAssignmentSpec>(schedules.Count);
        foreach (var block in schedules)
            instructors.Add(
                await ResolveScheduleInstructorAsync(
                    sessionRepository,
                    block,
                    common,
                    cache,
                    cancellationToken
                )
            );
        return instructors;
    }

    /// <summary>Disertante de la sesión o, si no lo indica, el común de la programación.</summary>
    private static Task<TrainingModuleSession.InstructorAssignmentSpec> ResolveScheduleInstructorAsync(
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
