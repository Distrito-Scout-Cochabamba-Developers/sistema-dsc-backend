using DSC.Application.Authorization;
using DSC.Application.DTOs;
using DSC.Application.Interfaces;
using DSC.Application.Notifications;
using DSC.Domain.Entities;
using DSC.Domain.Enums;
using DSC.Domain.Exceptions;
using DSC.Domain.Repositories;
using DSC.Domain.Services;

namespace DSC.Application.Commands;

/// <summary>Confirma en una sola transacción los niveles de un lote de cuadernillos.</summary>
public class ConfirmLevelsCommandHandler(
    IBookletRepository booklets,
    ISubmissionRepository submissions,
    ILeaderTrainingLevelRepository levels,
    IScoutLeaderRepository leaders,
    IReviewCommissionRepository commission,
    INotificationPublisher notifications,
    IUnitOfWork unitOfWork,
    ICurrentUser user,
    TimeProvider clock
)
{
    private readonly record struct Actor(long PersonId, long UserId);

    public Task<ConfirmLevelsResultDto> HandleAsync(
        ConfirmLevelsDto request,
        CancellationToken cancellationToken = default
    )
    {
        var actor = new Actor(
            user.RequireTrainingManager(),
            user.Id ?? throw new ResourceAccessDeniedException()
        );
        var decisions = DecisionsOf(request);
        return unitOfWork.ExecuteInTransactionAsync(
            ct => ConfirmAsync(decisions, actor, ct),
            cancellationToken
        );
    }

    private async Task<ConfirmLevelsResultDto> ConfirmAsync(
        SortedDictionary<long, bool> decisions,
        Actor actor,
        CancellationToken cancellationToken
    )
    {
        await commission.LockAsync(cancellationToken);
        // Un voluntario pasa de reservado a usado: sin este bloqueo, un tercer envío simultáneo del mismo
        // dirigente podría verlo libre.
        foreach (
            var leaderId in await booklets.ListLeaderIdsAsync(decisions.Keys, cancellationToken)
        )
            await leaders.LockLeaderAsync(leaderId, cancellationToken);

        var locked = new List<Booklet>();
        foreach (var id in decisions.Keys)
            locked.Add(
                await booklets.FindByIdForUpdateAsync(id, cancellationToken)
                    ?? throw new BookletNotFoundException()
            );
        if (locked.Any(x => x.Status != BookletStatus.ThirdSubmissionApproved))
            throw new LevelConfirmationNotPendingException();

        var confirmed = locked.Where(x => decisions[x.Id]).ToArray();
        var now = clock.GetUtcNow().UtcDateTime;
        foreach (var booklet in confirmed)
        {
            await GrantAsync(booklet, actor.UserId, now, cancellationToken);
            booklet.ConfirmLevel(actor.PersonId, now);
        }
        await booklets.SaveChangesAsync(cancellationToken);
        foreach (var booklet in confirmed)
            await NotifyAsync(booklet, cancellationToken);

        return new ConfirmLevelsResultDto(
            [.. confirmed.Select(x => x.Id)],
            [.. locked.Where(x => !decisions[x.Id]).Select(x => x.Id)]
        );
    }

    /// <summary>Registra el nivel, o usa el que ya está vigente, y los voluntarios presentados.</summary>
    private async Task GrantAsync(
        Booklet booklet,
        long userId,
        DateTime nowUtc,
        CancellationToken cancellationToken
    )
    {
        var level = await levels.FindCurrentAsync(
            booklet.LeaderPersonId,
            booklet.TrainingLevelId,
            cancellationToken
        );
        IReadOnlyCollection<long> alreadyUsed = [];
        if (level is null)
        {
            level = ScoutLeaderTrainingLevel.Grant(
                booklet.LeaderPersonId,
                booklet.TrainingLevelId,
                TrainingLevelOrigin.LevelConfirmation,
                nowUtc.ToBoliviaDate(),
                userId,
                nowUtc,
                certificateFileId: null,
                notes: null,
                nowUtc.ToBoliviaDate(),
                personLevels: []
            );
            levels.Add(level);
        }
        else
            alreadyUsed = await levels.ListUsedModuleIdsAsync(level.Id, cancellationToken);

        var third = booklet.ApprovedThirdSubmission;
        await submissions.LoadModuleCheckAsync(third, cancellationToken);
        foreach (var module in third.ModuleCheck?.Modules ?? [])
            if (!module.Mandatory && !alreadyUsed.Contains(module.TrainingModuleId))
                levels.AddUse(VoluntaryModuleUse.Record(level, module.TrainingModuleId));
    }

    private async Task NotifyAsync(Booklet booklet, CancellationToken cancellationToken)
    {
        await notifications.PublishAsync(
            LevelConfirmationNotifications.ToLeader(booklet),
            [booklet.LeaderPersonId],
            cancellationToken
        );
        if (booklet.ClosureAdvisorPersonId is { } advisorId)
            await notifications.PublishAsync(
                LevelConfirmationNotifications.ToAdvisor(booklet),
                [advisorId],
                cancellationToken
            );
    }

    /// <returns>Si se confirma cada cuadernillo, por id ascendente: el orden en que se bloquean.</returns>
    private static SortedDictionary<long, bool> DecisionsOf(ConfirmLevelsDto request)
    {
        if (request.Decisions is not { Count: > 0 } decisions)
            throw new RequestValidationException("Indica al menos un cuadernillo.");

        var result = new SortedDictionary<long, bool>();
        foreach (var item in decisions)
        {
            var confirm = item?.Decision switch
            {
                LevelDecisionCodes.Confirm => true,
                LevelDecisionCodes.NotYet => false,
                _ => throw new RequestValidationException(
                    "La decisión debe ser CONFIRM o NOT_YET."
                ),
            };
            if (!result.TryAdd(item.BookletId, confirm))
                throw new RequestValidationException("Hay un cuadernillo repetido en el lote.");
        }
        return result;
    }
}
