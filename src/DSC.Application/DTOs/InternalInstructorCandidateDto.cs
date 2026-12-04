namespace DSC.Application.DTOs;

/// <summary>
/// Candidato a disertante interno (dirigente con cuenta activa).
/// </summary>
public record class InternalInstructorCandidateDto(
    long UserId,
    long PersonId,
    string FullName,
    string Email,
    IReadOnlyList<string> Roles
);
