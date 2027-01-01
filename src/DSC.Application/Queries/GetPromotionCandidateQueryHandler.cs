using DSC.Application.DTOs;
using DSC.Application.Interfaces;
using DSC.Domain.Exceptions;

namespace DSC.Application.Queries;

/// <summary>Consulta si la persona de un Carnet de Identidad puede promoverse de Rover a dirigente.</summary>
public class GetPromotionCandidateQueryHandler(
    LookupSecretariatParticipantByCiQueryHandler lookup,
    ITrainingHistoryReadModel history
)
{
    public async Task<PromotionCandidateDto?> HandleAsync(
        LookupSecretariatParticipantByCiQuery query,
        CancellationToken cancellationToken
    )
    {
        var person = await lookup.HandleAsync(query, cancellationToken);
        if (person is null)
            return null;
        if (person.HasAccount)
            throw new LeaderRegistrationConflictException(
                LeaderRegistrationConflictReason.AccountExists
            );
        var programmings = await history.ListRoverProgrammingsAsync(
            person.PersonId,
            cancellationToken
        );
        if (programmings.Count == 0)
            throw new LeaderRegistrationConflictException(
                LeaderRegistrationConflictReason.NoRoverParticipation
            );
        return new PromotionCandidateDto(person, programmings);
    }
}
