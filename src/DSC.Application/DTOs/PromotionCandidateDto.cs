namespace DSC.Application.DTOs;

/// <summary>Persona que puede promoverse a dirigente y sus participaciones como Rover sin cuenta.</summary>
public record PromotionCandidateDto(
    SecretariatParticipantDto Person,
    IReadOnlyList<RoverProgrammingDto> Programmings
);
