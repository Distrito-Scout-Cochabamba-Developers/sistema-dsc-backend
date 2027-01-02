using DSC.Application.Authorization;
using DSC.Application.DTOs;
using DSC.Application.Interfaces;
using DSC.Domain.Enums;
using DSC.Domain.Exceptions;
using DSC.Domain.Services;

namespace DSC.Application.Queries;

public class GetTrainingHistoryQueryHandler(
    IResourceAccessGuard guard,
    ICurrentUser currentUser,
    ITrainingHistoryReadModel readModel,
    LeaderTrainingLevelsQuery levels,
    TimeProvider clock
)
{
    public Task<TrainingHistoryDto> HandleMineAsync(
        CancellationToken cancellationToken = default
    ) => BuildAsync(currentUser.PersonId ?? throw new LeaderNotFoundException(), cancellationToken);

    public Task<TrainingHistoryDto> HandleAsync(
        long personId,
        CancellationToken cancellationToken = default
    )
    {
        guard.EnsureCanAccess(personId, [.. TrainingHistoryReadRoles.All]);
        return BuildAsync(personId, cancellationToken);
    }

    private async Task<TrainingHistoryDto> BuildAsync(
        long personId,
        CancellationToken cancellationToken
    )
    {
        var leader =
            await readModel.FindLeaderAsync(personId, cancellationToken)
            ?? throw new LeaderNotFoundException();
        var asOf = clock.GetBoliviaToday();
        var currentLevels = (await levels.ListAsync(personId, cancellationToken))
            .Where(level => level.Current)
            .Select(level => new TrainingHistoryLevelDto(
                level.LevelCode,
                level.LevelName,
                level.LineCode,
                level.GrantedOn,
                level.GrantedAt,
                level.Origin,
                level.GrantedBy
            ))
            .ToArray();
        var usedOrReserved = (
            await readModel.ListUsedOrReservedModulesAsync(personId, cancellationToken)
        ).ToLookup(module => module.ModuleId);
        var mandatoryUses = (
            await readModel.ListMandatoryModuleUsesAsync(personId, cancellationToken)
        ).ToLookup(use => use.ModuleId);
        var modules = (await readModel.ListModulesAsync(personId, cancellationToken))
            .Select(row =>
                ToDto(row, usedOrReserved[row.ModuleId], mandatoryUses[row.ModuleId], asOf)
            )
            .OrderBy(module => module.ApprovalDate is null)
            .ThenByDescending(module => module.ApprovalDate)
            .ThenBy(module => module.ModuleName, StringComparer.CurrentCulture)
            .ThenBy(module => module.ModuleId)
            .ToArray();
        var taught = (await readModel.ListTaughtSessionsAsync(personId, cancellationToken))
            .GroupBy(session => (session.ModuleId, session.ModuleName))
            .Select(module => ToTaughtDto(module.Key.ModuleId, module.Key.ModuleName, module, asOf))
            .OrderBy(module => module.ModuleName, StringComparer.CurrentCulture)
            .ThenBy(module => module.ModuleId)
            .ToArray();
        var rover = await readModel.ListRoverProgrammingsAsync(personId, cancellationToken);
        return new TrainingHistoryDto(leader, asOf, currentLevels, modules, taught, rover);
    }

    private static TrainingHistoryTaughtModuleDto ToTaughtDto(
        long moduleId,
        string moduleName,
        IEnumerable<TaughtSession> sessions,
        DateOnly asOf
    )
    {
        var dates = sessions.Select(session => session.Date).ToArray();
        var delivered = dates.Where(date => date < asOf).ToArray();
        var pending = dates.Where(date => date >= asOf).ToArray();
        return new TrainingHistoryTaughtModuleDto(
            moduleId,
            moduleName,
            delivered.Length,
            delivered.Length > 0 ? delivered.Max() : null,
            pending.Length,
            pending.Length > 0 ? pending.Min() : null
        );
    }

    private static TrainingHistoryModuleDto ToDto(
        TrainingHistoryModuleRow row,
        IEnumerable<UsedOrReservedModule> usedOrReserved,
        IEnumerable<MandatoryModuleUse> mandatoryUses,
        DateOnly asOf
    )
    {
        // El uso y la reserva son del módulo aprobado, no de los intentos fallidos del mismo módulo.
        UsedOrReservedModule[] applicable = row.Approved ? [.. usedOrReserved] : [];
        UsedInLevelDto[] uses = row.Approved
            ?
            [
                .. applicable
                    .Where(x => x.ConfirmedOn is not null)
                    .Select(x => new UsedInLevelDto(x.LevelCode, x.ConfirmedOn!.Value))
                    .Concat(
                        mandatoryUses.Select(x => new UsedInLevelDto(x.LevelCode, x.ConfirmedOn))
                    )
                    .OrderByDescending(x => x.ConfirmedOn)
                    .DistinctBy(x => x.LevelCode),
            ]
            : [];
        var reservation = applicable.FirstOrDefault(x => x.ConfirmedOn is null);
        var mandatory = row.MandatoryForLevelCodes.Count > 0;
        return new TrainingHistoryModuleDto(
            row.ModuleId,
            row.ModuleName,
            row.LineCodes,
            mandatory ? TrainingModuleKindCodes.Mandatory : TrainingModuleKindCodes.Voluntary,
            row.MandatoryForLevelCodes,
            row.Approved,
            row.ApprovalDate,
            PresentableModuleEvaluator.IsPresentable(
                new PresentableModuleCandidate(
                    row.ApprovalDate,
                    [],
                    mandatory,
                    [.. applicable.Select(x => x.LevelId)]
                ),
                asOf
            ),
            uses,
            reservation?.LevelCode,
            row.RegisteredBy is null
                ? TrainingOriginCodes.System
                : TrainingOriginCodes.ManualRegistration,
            row.RegisteredBy,
            row.CertificateFileId
        );
    }
}
