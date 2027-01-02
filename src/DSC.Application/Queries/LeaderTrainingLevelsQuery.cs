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
public class LeaderTrainingLevelsQuery(
    ILeaderTrainingLevelRepository repository,
    IScoutLeaderRepository leaders
)
{
    public async Task<IReadOnlyList<LeaderTrainingLevelDto>> ListAsync(
        long personId,
        CancellationToken cancellationToken = default
    ) => (await LoadAsync(personId, cancellationToken)).Select(ToDto).ToArray();

    /// <exception cref="TrainingLevelGrantNotFoundException">404</exception>
    public async Task<LeaderTrainingLevelDto> GetAsync(
        long personId,
        long id,
        CancellationToken cancellationToken = default
    ) =>
        ToDto(
            await repository.FindWithDetailsAsync(personId, id, cancellationToken)
                ?? throw new TrainingLevelGrantNotFoundException()
        );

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
        if (!await leaders.LeaderExistsAsync(personId, cancellationToken))
            throw new LeaderNotFoundException();
        return await repository.ListByPersonAsync(personId, cancellationToken);
    }

    private static LeaderTrainingLevelDto ToDto(ScoutLeaderTrainingLevel level) =>
        new(
            level.Id,
            level.TrainingLevel.Code,
            level.TrainingLevel.Name,
            level.TrainingLevel.TrainingLine.Code,
            level.GrantedOn,
            level.GrantedAt,
            level.Origin.ToCode(),
            PersonRefDto.From(level.GrantedByUser.Person),
            level.CertificateFileId,
            level.IsCurrent,
            level is { WithdrawnAt: { } withdrawnAt, WithdrawnByUser: { } withdrawnBy }
                ? new TrainingLevelWithdrawalDto(
                    level.WithdrawalReason!,
                    withdrawnAt,
                    PersonRefDto.From(withdrawnBy.Person)
                )
                : null
        );
}
