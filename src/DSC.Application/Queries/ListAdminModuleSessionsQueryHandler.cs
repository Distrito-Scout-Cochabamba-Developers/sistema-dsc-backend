using DSC.Application.DTOs;
using DSC.Domain.Repositories;

namespace DSC.Application.Queries;

public record class ListAdminModuleSessionsQuery(long? ModuleId = null);

public class ListAdminModuleSessionsQueryHandler(
    ITrainingModuleSessionRepository sessionRepository,
    ITrainingModuleRepository moduleRepository,
    TimeProvider? timeProvider = null
)
{
    public async Task<IReadOnlyList<AdminModuleSessionDto>> HandleAsync(
        ListAdminModuleSessionsQuery query,
        CancellationToken cancellationToken = default
    )
    {
        if (query.ModuleId.HasValue)
        {
            _ =
                await moduleRepository.GetByIdAsync(query.ModuleId.Value, cancellationToken)
                ?? throw new KeyNotFoundException(
                    $"No se encontró ningún módulo de capacitación con el id '{query.ModuleId.Value}'."
                );
        }

        var utcNow = (timeProvider ?? TimeProvider.System).GetUtcNow();
        var sessions = await sessionRepository.ListForAdminAsync(query.ModuleId, cancellationToken);

        return sessions
            .Select(session => AdminSessionMapping.ToDto(session, utcNow))
            .OrderByDescending(session => session.StartsAt)
            .ThenByDescending(session => session.Id)
            .ToArray();
    }
}
