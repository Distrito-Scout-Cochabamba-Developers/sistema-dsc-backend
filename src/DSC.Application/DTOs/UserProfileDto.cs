namespace DSC.Application.DTOs;

/// <param name="FullName">Nombres y apellidos de la persona de la cuenta.</param>
public record UserProfileDto(
    long Id,
    long PersonId,
    string Username,
    string Email,
    string FullName,
    IReadOnlyCollection<string> Roles
);
