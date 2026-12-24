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
                level.Origin,
                level.GrantedBy
            ))
            .ToArray();
        var commitments = (
            await readModel.ListCommitmentsAsync(personId, cancellationToken)
        ).ToLookup(commitment => commitment.ModuleId);
        var modules = (await readModel.ListModulesAsync(personId, cancellationToken))
            .Select(row => ToDto(row, commitments[row.ModuleId], asOf))
            .OrderBy(module => module.ApprovalDate is null)
            .ThenByDescending(module => module.ApprovalDate)
            .ThenBy(module => module.ModuleName, StringComparer.CurrentCulture)
            .ThenBy(module => module.ModuleId)
            .ToArray();
        return new TrainingHistoryDto(leader, asOf, currentLevels, modules);
    }

    private static TrainingHistoryModuleDto ToDto(
        TrainingHistoryModuleRow row,
        IEnumerable<VoluntaryModuleCommitment> moduleCommitments,
        DateOnly asOf
    )
    {
        // El uso y la reserva son del módulo aprobado, no de los intentos fallidos del mismo módulo.
        VoluntaryModuleCommitment[] commitments = row.Approved ? [.. moduleCommitments] : [];
        var use = commitments.Where(x => x.ConfirmedOn is not null).MaxBy(x => x.ConfirmedOn);
        var reservation = commitments.FirstOrDefault(x => x.ConfirmedOn is null);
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
                    [.. commitments.Select(x => x.LevelId)]
                ),
                asOf
            ),
            use is { ConfirmedOn: { } confirmedOn }
                ? new UsedInLevelDto(use.LevelCode, confirmedOn)
                : null,
            reservation?.LevelCode,
            row.RegisteredBy is null
                ? TrainingOriginCodes.System
                : TrainingOriginCodes.ManualRegistration,
            row.RegisteredBy,
            row.CertificateFileId
        );
    }
}
