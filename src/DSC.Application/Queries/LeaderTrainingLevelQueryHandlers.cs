using DSC.Application.Authorization;
using DSC.Application.DTOs;
using DSC.Domain.Entities;
using DSC.Domain.Enums;
using DSC.Domain.Exceptions;
using DSC.Domain.Repositories;
using DSC.Domain.Services;

namespace DSC.Application.Queries;

/// <summary>
/// Niveles otorgados de un dirigente y su elegibilidad como Asesor Personal de Formación, sin
/// autorización: quien la reutilice (historial, elección de asesor, Comisión Revisora) valida el acceso.
/// </summary>
public class LeaderTrainingLevelsQuery(ILeaderTrainingLevelRepository repository)
{
    /// <exception cref="LeaderNotFoundException">404</exception>
    public async Task<IReadOnlyList<LeaderTrainingLevelDto>> ListAsync(
        long personId,
        CancellationToken cancellationToken = default
    ) => (await LoadAsync(personId, cancellationToken)).Select(ToDto).ToArray();

    /// <exception cref="LeaderNotFoundException">404</exception>
    public async Task<TrainingAdvisorEligibilityDto> GetAdvisorEligibilityAsync(
        long personId,
        CancellationToken cancellationToken = default
    )
    {
        var missing = TrainingAdvisorEligibility.MissingLevelCodes(
            await LoadAsync(personId, cancellationToken)
        );
        return new TrainingAdvisorEligibilityDto(personId, missing.Count == 0, missing);
    }

    private async Task<IReadOnlyList<ScoutLeaderTrainingLevel>> LoadAsync(
        long personId,
        CancellationToken cancellationToken
    )
    {
        if (!await repository.LeaderExistsAsync(personId, cancellationToken))
            throw new LeaderNotFoundException();
        return await repository.ListByPersonAsync(personId, cancellationToken);
    }

    private static LeaderTrainingLevelDto ToDto(ScoutLeaderTrainingLevel level) =>
        new(
            level.TrainingLevel.Code,
            level.TrainingLevel.Name,
            level.TrainingLevel.TrainingLine.Code,
            level.GrantedOn,
            level.Origin == TrainingLevelOrigin.LevelConfirmation
                ? "LEVEL_CONFIRMATION"
                : "MANUAL_REGISTRATION",
            PersonRef(level.GrantedByUser),
            level.CertificateFileId,
            level.IsCurrent,
            level is { WithdrawnAt: { } withdrawnAt, WithdrawnByUser: { } withdrawnBy }
                ? new TrainingLevelWithdrawalDto(
                    level.WithdrawalReason!,
                    withdrawnAt,
                    PersonRef(withdrawnBy)
                )
                : null
        );

    private static PersonRefDto PersonRef(User user) => new(user.Person.Id, user.Person.FullName);
}

public class GetLeaderTrainingLevelsQueryHandler(
    IResourceAccessGuard guard,
    LeaderTrainingLevelsQuery query
)
{
    /// <exception cref="ResourceAccessDeniedException">403, antes de comprobar existencia.</exception>
    public Task<IReadOnlyList<LeaderTrainingLevelDto>> HandleAsync(
        long personId,
        CancellationToken cancellationToken = default
    )
    {
        guard.EnsureCanAccess(personId, [.. TrainingHistoryReadRoles.All]);
        return query.ListAsync(personId, cancellationToken);
    }
}

public class GetTrainingAdvisorEligibilityQueryHandler(
    IResourceAccessGuard guard,
    LeaderTrainingLevelsQuery query
)
{
    /// <exception cref="ResourceAccessDeniedException">403, antes de comprobar existencia.</exception>
    public Task<TrainingAdvisorEligibilityDto> HandleAsync(
        long personId,
        CancellationToken cancellationToken = default
    )
    {
        guard.EnsureCanAccess(personId, [.. TrainingHistoryReadRoles.All]);
        return query.GetAdvisorEligibilityAsync(personId, cancellationToken);
    }
}
