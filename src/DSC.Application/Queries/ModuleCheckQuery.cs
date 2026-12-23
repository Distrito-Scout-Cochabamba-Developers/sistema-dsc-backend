using DSC.Application.Interfaces;
using DSC.Domain.Entities;
using DSC.Domain.Exceptions;
using DSC.Domain.Repositories;
using DSC.Domain.Services;

namespace DSC.Application.Queries;

/// <summary>Coteja a hoy, en Bolivia, los módulos presentables de un dirigente para el nivel de su cuadernillo.</summary>
public class ModuleCheckQuery(
    IApprovedModulesQuery modules,
    ITrainingLevelRepository levels,
    TimeProvider clock
)
{
    public async Task<ModuleCheck> CalculateAsync(
        Booklet booklet,
        CancellationToken cancellationToken = default
    )
    {
        var levelCode = booklet.TrainingLevel.Code;
        var level =
            await levels.GetByCodeAsync(levelCode, cancellationToken)
            ?? throw new CatalogMissingException("training_level", levelCode);
        return ModuleCheck.Calculate(
            level,
            await modules.ListAsync(booklet.LeaderPersonId, cancellationToken),
            clock.GetBoliviaToday()
        );
    }
}
