using DSC.Domain.Entities;
using DSC.Domain.Enums;

namespace DSC.Application.DTOs;

public sealed record AssignedBookletDto(
    long Id,
    PersonRefDto Leader,
    string LevelCode,
    BranchDto Branch
);

/// <param name="PendingSubmissionId">Envío en revisión; nulo si no hay o si la asignación ya no está vigente.</param>
public sealed record ReviewAssignmentDto(
    long Id,
    AssignedBookletDto Booklet,
    string Status,
    DateTime AssignedAt,
    long? PendingSubmissionId
)
{
    public static ReviewAssignmentDto From(ReviewAssignment assignment, Booklet booklet) =>
        new(
            assignment.Id,
            new AssignedBookletDto(
                booklet.Id,
                PersonRefDto.From(booklet.Leader),
                booklet.TrainingLevel.Code,
                new BranchDto(booklet.Branch!.Code, booklet.Branch.Name)
            ),
            assignment.Status.ToCode(),
            assignment.AssignedAt,
            assignment.IsCurrent ? booklet.SubmissionUnderReview?.Id : null
        );
}
