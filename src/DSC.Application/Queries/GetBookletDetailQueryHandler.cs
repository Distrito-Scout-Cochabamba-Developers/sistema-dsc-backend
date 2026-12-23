using DSC.Application.Authorization;
using DSC.Application.DTOs;
using DSC.Application.Interfaces;
using DSC.Domain.Exceptions;
using DSC.Domain.Repositories;

namespace DSC.Application.Queries;

public class GetBookletDetailQueryHandler(
    IBookletRepository booklets,
    ISubmissionRepository submissions,
    IAdvisoryRepository advisories,
    IBookletReviewAssignmentsQuery reviewAssignments,
    BookletDtoFactory bookletDtos,
    BookletAccess access
)
{
    public async Task<BookletDetailDto> HandleAsync(
        long id,
        CancellationToken cancellationToken = default
    )
    {
        access.EnsureSupervision();

        var booklet =
            await booklets.FindByIdAsync(id, cancellationToken)
            ?? throw new BookletNotFoundException();

        var bookletDto = await bookletDtos.CreateAsync(booklet, cancellationToken);
        var submissionDtos = (await submissions.ListByBookletAsync(id, cancellationToken))
            .Select(SubmissionDto.From)
            .ToArray();
        var advisoryDtos = (await advisories.ListByBookletAsync(id, cancellationToken))
            .Select(AdvisoryDto.From)
            .ToArray();
        var assignmentDtos = await reviewAssignments.ListByBookletAsync(id, cancellationToken);

        return new BookletDetailDto(bookletDto, submissionDtos, advisoryDtos, assignmentDtos);
    }
}
