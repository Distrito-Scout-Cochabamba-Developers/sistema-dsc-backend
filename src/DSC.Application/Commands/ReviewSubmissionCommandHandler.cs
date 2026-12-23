using DSC.Application.DTOs;
using DSC.Application.Interfaces;
using DSC.Application.Notifications;
using DSC.Domain.Entities;
using DSC.Domain.Enums;
using DSC.Domain.Exceptions;
using DSC.Domain.Repositories;

namespace DSC.Application.Commands;

/// <summary>El revisor vigente termina la revisión de un envío y se avisa a su asesor y a su dirigente.</summary>
public class ReviewSubmissionCommandHandler(
    IBookletRepository booklets,
    ISubmissionRepository submissions,
    INotificationPublisher notifications,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    TimeProvider clock
)
{
    public Task<SubmissionDto> HandleAsync(
        long submissionId,
        ReviewSubmissionRequest request,
        CancellationToken cancellationToken = default
    )
    {
        var reviewerId = currentUser.PersonId ?? throw new ResourceAccessDeniedException();
        var result = ResultOf(request);
        var observed = ObservedOf(request);
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var bookletId =
                    await submissions.FindBookletIdAsync(submissionId, ct)
                    ?? throw new SubmissionNotFoundException();
                var booklet = (await booklets.FindByIdForUpdateAsync(bookletId, ct))!;
                await submissions.LoadFilesAsync(
                    booklet.Submissions.Single(x => x.Id == submissionId),
                    ct
                );
                var submission = booklet.FinishReview(
                    submissionId,
                    reviewerId,
                    result,
                    observed,
                    clock.GetUtcNow().UtcDateTime
                );
                await booklets.SaveChangesAsync(ct);
                await NotifyAsync(booklet, submission, ct);
                return SubmissionDto.From((await submissions.FindByIdAsync(submissionId, ct))!);
            },
            cancellationToken
        );
    }

    private async Task NotifyAsync(
        Booklet booklet,
        Submission submission,
        CancellationToken cancellationToken
    )
    {
        await notifications.PublishAsync(
            SubmissionNotifications.ReviewFinishedToLeader(booklet, submission),
            [booklet.LeaderPersonId],
            cancellationToken
        );
        if (booklet.AcceptedAdvisorPersonId is { } advisorId)
            await notifications.PublishAsync(
                SubmissionNotifications.ReviewFinishedToAdvisor(booklet, submission),
                [advisorId],
                cancellationToken
            );
    }

    private static SubmissionStatus ResultOf(ReviewSubmissionRequest request) =>
        request.Result switch
        {
            SubmissionStatusCodes.Observed => SubmissionStatus.Observed,
            SubmissionStatusCodes.Approved => SubmissionStatus.Approved,
            _ => throw new RequestValidationException("El resultado debe ser OBSERVED o APPROVED."),
        };

    private static ObservedFile[] ObservedOf(ReviewSubmissionRequest request) =>
        [
            .. (request.Observations ?? []).Select(x =>
                x is null
                    ? throw new RequestValidationException("Hay una observación vacía.")
                    : new ObservedFile(x.SubmissionFileId, x.Text)
            ),
        ];
}
