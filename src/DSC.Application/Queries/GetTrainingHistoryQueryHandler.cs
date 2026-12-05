using DSC.Application.Authorization;
using DSC.Application.DTOs;
using DSC.Application.Interfaces;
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
    /// <exception cref="LeaderNotFoundException">404 si la sesión no tiene dirigente asociado.</exception>
    public Task<TrainingHistoryDto> HandleMineAsync(
        CancellationToken cancellationToken = default
    ) => BuildAsync(currentUser.PersonId ?? throw new LeaderNotFoundException(), cancellationToken);

    /// <exception cref="ResourceAccessDeniedException">403, antes de comprobar existencia.</exception>
    /// <exception cref="LeaderNotFoundException">404</exception>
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
                level.Origin,
                level.GrantedBy
            ))
            .ToArray();
        var modules = (await readModel.ListModulesAsync(personId, cancellationToken))
            .Select(row => ToDto(row, asOf))
            .OrderBy(module => module.ApprovalDate is null)
            .ThenByDescending(module => module.ApprovalDate)
            .ThenBy(module => module.ModuleName, StringComparer.CurrentCulture)
            .ThenBy(module => module.ModuleId)
            .ToArray();
        return new TrainingHistoryDto(leader, asOf, currentLevels, modules);
    }

    private static TrainingHistoryModuleDto ToDto(TrainingHistoryModuleRow row, DateOnly asOf)
    {
        var mandatory = row.MandatoryForLevelCodes.Count > 0;
        var approvalDate = row.Approved ? row.ApprovalDate : null;
        return new TrainingHistoryModuleDto(
            row.ModuleId,
            row.ModuleId.ToString(System.Globalization.CultureInfo.InvariantCulture),
            row.ModuleName,
            row.LineCodes,
            mandatory ? "MANDATORY" : "VOLUNTARY",
            row.MandatoryForLevelCodes,
            row.Approved,
            approvalDate,
            PresentableModuleEvaluator.IsPresentable(
                new PresentableModuleCandidate(approvalDate, [], mandatory, []),
                asOf
            ),
            null,
            row.RegisteredBy is null ? "SYSTEM" : "MANUAL_REGISTRATION",
            row.RegisteredBy,
            row.CertificateFileId
        );
    }
}
