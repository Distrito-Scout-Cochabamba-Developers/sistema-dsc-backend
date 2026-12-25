using DSC.Application.DTOs;
using DSC.Domain.Entities;
using DSC.Domain.Exceptions;
using DSC.Domain.Repositories;

namespace DSC.Application.Commands;

internal static class FacilityWriter
{
    public static async Task<(string Name, short? Capacity)> ValidateAsync(
        IFacilityRepository repository,
        WriteFacilityDto body,
        long? currentId,
        CancellationToken cancellationToken
    )
    {
        var name = string.Join(
            ' ',
            (body.Name ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
        );
        if (name.Length == 0)
            throw new RequestValidationException("El nombre del lugar es obligatorio.");
        if (name.Length > Facility.MaxNameLength)
            throw new RequestValidationException(
                $"El nombre del lugar no puede superar {Facility.MaxNameLength} caracteres."
            );
        if (body.Capacity is < 1 or > short.MaxValue)
            throw new RequestValidationException(
                $"La capacidad debe estar entre 1 y {short.MaxValue} personas, o quedar vacía."
            );

        var existing = await repository.GetByNameAsync(name, cancellationToken);
        if (existing is not null && existing.Id != currentId)
            throw new InvalidOperationException(
                existing.IsActive
                    ? $"Ya existe el lugar '{existing.Name}'."
                    : $"El lugar '{existing.Name}' ya existe, pero está desactivado. Reactívalo."
            );

        return (name, (short?)body.Capacity);
    }

    public static async Task<Facility> GetAsync(
        IFacilityRepository repository,
        long id,
        CancellationToken cancellationToken
    ) =>
        await repository.GetTrackedByIdAsync(id, cancellationToken)
        ?? throw new KeyNotFoundException($"No se encontró el lugar con el id '{id}'.");
}
