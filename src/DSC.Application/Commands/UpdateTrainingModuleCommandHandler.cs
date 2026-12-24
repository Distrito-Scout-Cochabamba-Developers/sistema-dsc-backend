using DSC.Application.DTOs;
using DSC.Domain.Entities;
using DSC.Domain.Exceptions;
using DSC.Domain.Repositories;
using DSC.Domain.ValueObjects;

namespace DSC.Application.Commands;

public record class UpdateTrainingModuleCommand(long Id, WriteTrainingModuleDto Body);

public class UpdateTrainingModuleCommandHandler(
    ITrainingModuleRepository moduleRepository,
    ITrainingLineRepository trainingLineRepository,
    ITrainingLevelRepository trainingLevelRepository
)
{
    public async Task<UpdatedTrainingModuleDto> HandleAsync(
        UpdateTrainingModuleCommand command,
        CancellationToken cancellationToken = default
    )
    {
        if (command.Id <= 0)
            throw new RequestValidationException("El id debe ser un número positivo.");

        var name = NormalizeRequired(command.Body.Name, "El nombre es obligatorio.");

        if (name.Length > 150)
            throw new RequestValidationException("El nombre no puede superar 150 caracteres.");

        var module = await moduleRepository.GetTrackedByIdAsync(command.Id, cancellationToken);
        if (module is null)
            throw new KeyNotFoundException(
                $"No se encontró ningún módulo de capacitación con el id '{command.Id}'."
            );

        var exists = await moduleRepository.ExistsByNameAsync(name, command.Id, cancellationToken);
        if (exists)
            throw new InvalidOperationException($"Ya existe un módulo con el nombre '{name}'.");

        var lines = await CreateTrainingModuleCommandHandler.ResolveLinesAsync(
            command.Body.TrainingLineCodes,
            trainingLineRepository,
            cancellationToken
        );

        module.Name = name;
        module.Description = NormalizeOptional(command.Body.Description);
        var lineIds = lines.Select(line => line.Id).ToHashSet();
        var removedLinks = module
            .ModuleLines.Where(link => !lineIds.Contains(link.TrainingLineId))
            .ToArray();
        foreach (var link in removedLinks)
            module.ModuleLines.Remove(link);
        foreach (
            var lineId in lineIds.Where(id =>
                !module.ModuleLines.Any(link => link.TrainingLineId == id)
            )
        )
            module.ModuleLines.Add(new TrainingModuleLine { TrainingLineId = lineId });

        await moduleRepository.SaveChangesAsync(cancellationToken);

        var updated =
            await moduleRepository.GetByIdAsync(command.Id, cancellationToken)
            ?? throw new InvalidOperationException(
                "El módulo se actualizó pero no se pudo recargar."
            );

        var dto = TrainingModuleMapping.ToDto(updated);
        return new(
            dto.Id,
            dto.Name,
            dto.Description,
            dto.TrainingLines,
            await ListUnreachableLevelsAsync(
                command.Id,
                [.. removedLinks.Select(link => link.TrainingLineId)],
                cancellationToken
            )
        );
    }

    private async Task<IReadOnlyList<UnreachableLevelDto>> ListUnreachableLevelsAsync(
        long moduleId,
        IReadOnlyCollection<TrainingLineId> removedLineIds,
        CancellationToken cancellationToken
    )
    {
        if (removedLineIds.Count == 0)
            return [];

        var levels = await trainingLevelRepository.ListRequiringModuleAsync(
            moduleId,
            cancellationToken
        );
        return
        [
            .. from level in levels
            where removedLineIds.Contains(level.TrainingLineId)
            from requirement in level.Requirements
            where !requirement.IsMinimumReachableIn(level.TrainingLineId)
            select new UnreachableLevelDto(
                level.Code,
                level.Name,
                level.TrainingLine.Code,
                requirement.MinMandatoryModulesCount,
                requirement.CountEligibleIn(level.TrainingLineId)
            ),
        ];
    }

    private static string NormalizeRequired(string? value, string message)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new RequestValidationException(message);

        return value.Trim();
    }

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
