using DSC.Application.DTOs;
using DSC.Domain.Repositories;
using DSC.Domain.Services;

namespace DSC.Application.Queries;

/// <summary>
/// Búsqueda de dirigentes con cuenta activa para asignar como disertantes internos.
/// </summary>
public record class SearchInternalInstructorsQuery(string? Search = null, int Limit = 20);

/// <summary>
/// Consulta de candidatos a disertante interno (solo usuarios activos no Rover).
/// </summary>
public class SearchInternalInstructorsQueryHandler(
    ITrainingModuleSessionRepository sessionRepository,
    TimeProvider? timeProvider = null
)
{
    public async Task<IReadOnlyList<InternalInstructorCandidateDto>> HandleAsync(
        SearchInternalInstructorsQuery query,
        CancellationToken cancellationToken = default
    )
    {
        var todayBolivia = (timeProvider ?? TimeProvider.System).GetBoliviaToday();
        var limit = Math.Clamp(query.Limit, 1, 50);
        var users = await sessionRepository.SearchActiveInstructorCandidatesAsync(
            query.Search,
            limit,
            cancellationToken
        );

        return users
            .Select(user => new InternalInstructorCandidateDto(
                user.Id,
                user.PersonId,
                user.Person.FullName,
                user.Email,
                user.GetActiveRoleCodes(todayBolivia).ToArray()
            ))
            .ToArray();
    }
}
