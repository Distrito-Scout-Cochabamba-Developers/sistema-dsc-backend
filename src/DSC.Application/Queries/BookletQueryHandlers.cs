using DSC.Application.Authorization;
using DSC.Application.DTOs;
using DSC.Application.Interfaces;
using DSC.Domain.Enums;
using DSC.Domain.Exceptions;
using DSC.Domain.Repositories;

namespace DSC.Application.Queries;

public class GetMyBookletsQueryHandler(
    IBookletRepository booklets,
    BookletStartQuery startQuery,
    ITrainingLevelRepository levels,
    BookletDtoFactory dtos,
    ICurrentUser currentUser
)
{
    public async Task<MyBookletsDto> HandleAsync(CancellationToken cancellationToken = default)
    {
        var personId = currentUser.PersonId ?? throw new ResourceAccessDeniedException();
        var mine = await booklets.ListByLeaderAsync(personId, cancellationToken);
        var start = await startQuery.EvaluateAsync(personId, mine, cancellationToken);
        var level = start.LevelCode is null
            ? null
            : await levels.GetByCodeAsync(start.LevelCode, cancellationToken);

        return new MyBookletsDto(
            new BookletStartDto(
                start.CanStart,
                start.LevelCode,
                level?.Name,
                start.BlockedReason?.ToCode()
            ),
            await dtos.CreateForLeaderAsync(personId, mine, cancellationToken)
        );
    }
}

public class GetBookletQueryHandler(
    IBookletRepository booklets,
    BookletAccess access,
    BookletDtoFactory dtos
)
{
    public async Task<BookletDto> HandleAsync(
        long id,
        CancellationToken cancellationToken = default
    )
    {
        var booklet =
            await booklets.FindByIdAsync(id, cancellationToken)
            ?? throw new BookletNotFoundException();
        access.EnsureCanRead(booklet);
        return await dtos.CreateAsync(booklet, cancellationToken);
    }
}
