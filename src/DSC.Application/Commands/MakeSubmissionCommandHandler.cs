using DSC.Application.DTOs;
using DSC.Application.Files;
using DSC.Application.Interfaces;
using DSC.Application.Notifications;
using DSC.Application.Queries;
using DSC.Domain.Entities;
using DSC.Domain.Enums;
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
    IReviewCommissionRepository commission,
    IReviewerAssigner reviewers,
    LeaderBranchResolver branches,
    KeyDateRules rules,
    IFileReceiver receiver,
    INotificationPublisher notifications,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    TimeProvider clock
)
{
    private sealed record Received(SubmissionFileKind Kind, ReceivedFile File);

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
        if (IsFirst(slot))
            await ConfirmBranchAsync(
                preview,
                request.ConfirmedBranchCode,
                clock.GetUtcNow().UtcDateTime,
                cancellationToken
            );
        var uploads = UploadsOf(request);

        var received = new List<Received>();
        try
        {
            foreach (var (kind, upload) in uploads)
                received.Add(
                    new(kind, await ReceiveAsync(kind, upload, userId, cancellationToken))
                );
            return await unitOfWork.ExecuteInTransactionAsync(
                ct => SubmitAsync(bookletId, advisorId, slot, request, received, ct),
                cancellationToken
            );
        }
        catch
        {
            foreach (var (_, file) in received)
                await receiver.DiscardAsync(file);
            throw;
        }
    }

    private async Task<SubmissionDto> SubmitAsync(
        long bookletId,
        long advisorId,
        SubmissionSlot slot,
        MakeSubmissionRequest request,
        IReadOnlyList<Received> received,
        CancellationToken cancellationToken
    )
    {
        // Elegir revisor exige la Comisión Revisora bloqueada, siempre antes que el cuadernillo.
        if (IsFirst(slot))
            await commission.LockAsync(cancellationToken);
        var booklet =
            await booklets.FindByIdForUpdateAsync(bookletId, cancellationToken)
            ?? throw new BookletNotFoundException();
        EnsureAdvisor(booklet, advisorId);
        booklet.EnsureNextSubmissionIs(slot);

        var now = clock.GetUtcNow().UtcDateTime;
        if (IsFirst(slot))
            await ConfirmBranchAsync(booklet, request.ConfirmedBranchCode, now, cancellationToken);
        var submission = booklet.Submit(
            slot,
            advisorId,
            [.. received.Select(x => SubmissionFile.Create(x.Kind, x.File.ToAsset()))],
            now
        );
        await booklets.SaveChangesAsync(cancellationToken);

        if (IsFirst(slot))
            await reviewers.AssignAsync(booklet, submission, cancellationToken);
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

    /// <summary>Comprueba la rama que confirmó el asesor y la fija con sus fechas clave.</summary>
    private async Task ConfirmBranchAsync(
        Booklet booklet,
        string? confirmedBranchCode,
        DateTime nowUtc,
        CancellationToken cancellationToken
    )
    {
        var branch = await branches.GetCurrentAsync(booklet.LeaderPersonId, cancellationToken);
        if (booklet.IsBranchUpdatePending(branch.Id))
            throw new BranchUpdatePendingException();
        if (string.IsNullOrWhiteSpace(confirmedBranchCode))
            throw new RequestValidationException("Confirma la rama actual del dirigente.");
        if (confirmedBranchCode != branch.Code)
            throw new BranchMismatchException();

        booklet.ConfirmBranch(
            branch.Id,
            KeyDateCalculator.Calculate(
                nowUtc.ToBoliviaDate(),
                booklet.TrainingLevel.Code,
                branch.Code,
                rules
            )
        );
    }

    private async Task<ReceivedFile> ReceiveAsync(
        SubmissionFileKind kind,
        SubmissionUpload upload,
        long userId,
        CancellationToken cancellationToken
    )
    {
        await using var content = upload.OpenContent();
        try
        {
            return await receiver.ReceiveAsync(
                content,
                upload.Name,
                upload.ContentType,
                SubmissionFiles.PurposeCodeOf(kind),
                userId,
                cancellationToken
            );
        }
        catch (InvalidFileException ex)
        {
            throw new InvalidFileException($"{SubmissionFiles.LabelOf(kind)}: {ex.Message}");
        }
    }

    private static bool IsFirst(SubmissionSlot slot) => slot.Number == 1;

    private static void EnsureAdvisor(Booklet booklet, long personId)
    {
        if (!booklet.IsAdvisedBy(personId))
            throw new ResourceAccessDeniedException();
    }

    private static SubmissionSlot SlotOf(MakeSubmissionRequest request) =>
        request is { ExpectedNumber: { } number, ExpectedVersion: { } version }
            ? new SubmissionSlot(number, version)
            : throw new RequestValidationException("Indica el número y la versión del envío.");

    private static List<(SubmissionFileKind Kind, SubmissionUpload Upload)> UploadsOf(
        MakeSubmissionRequest request
    ) =>
        [
            (
                SubmissionFileKind.Booklet,
                request.Booklet
                    ?? throw MissingSubmissionFileException.For(SubmissionFileKind.Booklet)
            ),
            (
                SubmissionFileKind.ProgramCycle,
                request.ProgramCycle
                    ?? throw MissingSubmissionFileException.For(SubmissionFileKind.ProgramCycle)
            ),
            .. request.Attachments.Select(upload => (SubmissionFileKind.Attachment, upload)),
        ];
}
