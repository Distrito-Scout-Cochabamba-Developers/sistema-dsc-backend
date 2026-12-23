using DSC.Application.DTOs;
using DSC.Application.Interfaces;
using DSC.Application.Queries;
using DSC.Domain.Entities;
using DSC.Domain.Exceptions;
using DSC.Domain.Repositories;

namespace DSC.Application.Commands;

public class StartBookletCommandHandler(
    IBookletRepository booklets,
    IScoutLeaderRepository leaders,
    BookletStartQuery startQuery,
    ITrainingLevelRepository levels,
    AdvisoryRequester requester,
    BookletDtoFactory dtos,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    TimeProvider clock
)
{
    public Task<BookletDto> HandleAsync(
        ChooseAdvisorDto? request,
        CancellationToken cancellationToken = default
    )
    {
        var leaderId = currentUser.PersonId ?? throw new ResourceAccessDeniedException();
        return unitOfWork.ExecuteInTransactionAsync(
            ct => StartAsync(leaderId, request?.AdvisorPersonId, ct),
            cancellationToken
        );
    }

    private async Task<BookletDto> StartAsync(
        long leaderId,
        long? advisorPersonId,
        CancellationToken cancellationToken
    )
    {
        // El índice único distingue el nivel: sin este bloqueo, dos inicios simultáneos crearían uno de cada nivel.
        await leaders.LockLeaderAsync(leaderId, cancellationToken);
        var start = await startQuery.EvaluateAsync(
            leaderId,
            await booklets.ListByLeaderAsync(leaderId, cancellationToken),
            cancellationToken
        );
        var levelCode = start.EnsureAllowed();
        var advisorId = await requester.EnsureEligibleAsync(
            advisorPersonId,
            leaderId,
            cancellationToken
        );
        var level =
            await levels.GetByCodeAsync(levelCode, cancellationToken)
            ?? throw new CatalogMissingException("training_level", levelCode);

        var now = clock.GetUtcNow().UtcDateTime;
        var booklet = Booklet.Start(leaderId, level.Id, now);
        var advisory = Advisory.Request(booklet, advisorId, now);
        booklets.Add(booklet);
        await booklets.SaveChangesAsync(cancellationToken);

        await requester.NotifyAsync(advisory.Id, cancellationToken);
        var saved = (await booklets.FindByIdAsync(booklet.Id, cancellationToken))!;
        return await dtos.CreateAsync(saved, cancellationToken);
    }
}
