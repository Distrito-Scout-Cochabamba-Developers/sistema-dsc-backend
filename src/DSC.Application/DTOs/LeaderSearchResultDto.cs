namespace DSC.Application.DTOs;

public record class LeaderSearchResultDto(
    long PersonId,
    string FullName,
    string Ci,
    string? GroupName
);
