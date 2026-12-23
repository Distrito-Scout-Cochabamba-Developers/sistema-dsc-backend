using DSC.Application.Authorization;
using DSC.Application.DTOs;
using DSC.Domain.Exceptions;
using DSC.Domain.Repositories;

namespace DSC.Application.Queries;

public class ListSubmissionsQueryHandler(
    IBookletRepository booklets,
    ISubmissionRepository submissions,
    BookletAccess access
)
{
    public async Task<IReadOnlyList<SubmissionDto>> HandleAsync(
        long bookletId,
        CancellationToken cancellationToken = default
    )
    {
        var booklet =
            await booklets.FindByIdAsync(bookletId, cancellationToken)
            ?? throw new BookletNotFoundException();
        access.EnsureCanRead(booklet);
        var all = await submissions.ListByBookletAsync(bookletId, cancellationToken);
        return all.Select(SubmissionDto.From).ToArray();
    }
}
