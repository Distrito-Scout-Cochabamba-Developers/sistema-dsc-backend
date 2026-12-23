using DSC.Application.DTOs;
using DSC.Application.Files;
using DSC.Application.Interfaces;
using DSC.Application.Notifications;
using DSC.Domain.Entities;
using DSC.Domain.Exceptions;
using DSC.Domain.Repositories;
using DSC.Domain.Services;

namespace DSC.Application.Commands;

/// <summary>
/// El asesor hace el siguiente envío del cuadernillo. Los bytes se reciben antes de la transacción, para no
/// mantener bloqueos mientras se escriben, y se descartan si esta falla.
/// </summary>
public class MakeSubmissionCommandHandler(
    IBookletRepository booklets,
    ISubmissionRepository submissions,
    FirstSubmissionStep firstStep,
    ThirdSubmissionStep thirdStep,
    SubmissionFileIntake files,
    INotificationPublisher notifications,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    TimeProvider clock
)
{
    public async Task<SubmissionDto> HandleAsync(
        long bookletId,
        MakeSubmissionRequest request,
        CancellationToken cancellationToken = default
    )
    {
        if (currentUser is not { Id: { } userId, PersonId: { } advisorId })
            throw new ResourceAccessDeniedException();

        // Se valida antes de escribir en disco y otra vez con el cuadernillo bloqueado.
        var preview =
            await booklets.FindByIdAsync(bookletId, cancellationToken)
            ?? throw new BookletNotFoundException();
        EnsureAdvisor(preview, advisorId);
        var slot = SlotOf(request);
        preview.EnsureNextSubmissionIs(slot);
        await PrepareAsync(
            preview,
            slot,
            request,
            clock.GetUtcNow().UtcDateTime,
            cancellationToken
        );

        return await files.ReceiveAsync(
            request,
            userId,
            received =>
                unitOfWork.ExecuteInTransactionAsync(
                    ct =>
                        SubmitAsync(
                            bookletId,
                            preview.LeaderPersonId,
                            advisorId,
                            slot,
                            request,
                            received(),
                            ct
                        ),
                    cancellationToken
                ),
            cancellationToken
        );
    }

    private async Task<SubmissionDto> SubmitAsync(
        long bookletId,
        long leaderPersonId,
        long advisorId,
        SubmissionSlot slot,
        MakeSubmissionRequest request,
        IReadOnlyCollection<SubmissionFile> received,
        CancellationToken cancellationToken
    )
    {
        if (slot.IsFirst)
            await firstStep.LockCommissionAsync(cancellationToken);
        else if (slot.IsLast)
            await thirdStep.LockLeaderAsync(leaderPersonId, cancellationToken);
        var booklet =
            await booklets.FindByIdForUpdateAsync(bookletId, cancellationToken)
            ?? throw new BookletNotFoundException();
        EnsureAdvisor(booklet, advisorId);
        booklet.EnsureNextSubmissionIs(slot);

        var now = clock.GetUtcNow().UtcDateTime;
        var moduleCheck = await PrepareAsync(booklet, slot, request, now, cancellationToken);
        var submission = booklet.Submit(slot, advisorId, received, now, moduleCheck);
        await booklets.SaveChangesAsync(cancellationToken);

        if (slot.IsFirst)
            await firstStep.AssignReviewerAsync(booklet, cancellationToken);
        // En el primer envío le avisa su asignación.
        else if (booklet.CurrentReviewAssignment is { } assignment)
            await notifications.PublishAsync(
                SubmissionNotifications.ReadyForReview(booklet, submission),
                [assignment.ReviewerPersonId],
                cancellationToken
            );
        await notifications.PublishAsync(
            SubmissionNotifications.Made(
                booklet,
                submission,
                booklet.Advisories.First(a => a.AdvisorPersonId == advisorId).Advisor
            ),
            [booklet.LeaderPersonId],
            cancellationToken
        );
        return SubmissionDto.From(
            (await submissions.FindByIdAsync(submission.Id, cancellationToken))!
        );
    }

    /// <summary>Valida lo propio de cada envío y devuelve el cotejo, solo en el tercero.</summary>
    private async Task<ModuleCheck?> PrepareAsync(
        Booklet booklet,
        SubmissionSlot slot,
        MakeSubmissionRequest request,
        DateTime nowUtc,
        CancellationToken cancellationToken
    )
    {
        if (slot.IsLast)
            return await thirdStep.CheckAsync(
                booklet,
                request.PresentedModuleIds,
                cancellationToken
            );
        if (request.PresentedModuleIds.Count > 0)
            throw new RequestValidationException(
                "Los módulos solo se presentan en el tercer envío."
            );
        if (slot.IsFirst)
            await firstStep.ConfirmBranchAsync(
                booklet,
                request.ConfirmedBranchCode,
                nowUtc,
                cancellationToken
            );
        return null;
    }

    private static void EnsureAdvisor(Booklet booklet, long personId)
    {
        if (!booklet.IsAdvisedBy(personId))
            throw new ResourceAccessDeniedException();
    }

    private static SubmissionSlot SlotOf(MakeSubmissionRequest request) =>
        request is { ExpectedNumber: { } number, ExpectedVersion: { } version }
            ? new SubmissionSlot(number, version)
            : throw new RequestValidationException("Indica el número y la versión del envío.");
}
