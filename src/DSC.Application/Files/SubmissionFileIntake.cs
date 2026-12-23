using DSC.Application.DTOs;
using DSC.Domain.Entities;
using DSC.Domain.Enums;
using DSC.Domain.Exceptions;

namespace DSC.Application.Files;

/// <summary>Recibe los archivos de un envío y los descarta si el envío no llega a guardarse.</summary>
public class SubmissionFileIntake(IFileReceiver receiver)
{
    private sealed record Received(SubmissionFileKind Kind, ReceivedFile File);

    /// <param name="submit">Guarda el envío; puede pedir los archivos más de una vez si se reintenta.</param>
    /// <exception cref="MissingSubmissionFileException">400</exception>
    public async Task<T> ReceiveAsync<T>(
        MakeSubmissionRequest request,
        long userId,
        Func<Func<SubmissionFile[]>, Task<T>> submit,
        CancellationToken cancellationToken
    )
    {
        var uploads = UploadsOf(request);
        var received = new List<Received>();
        try
        {
            foreach (var (kind, upload) in uploads)
                received.Add(
                    new(kind, await ReceiveAsync(kind, upload, userId, cancellationToken))
                );
            return await submit(() =>
                [.. received.Select(x => SubmissionFile.Create(x.Kind, x.File.ToAsset()))]
            );
        }
        catch
        {
            foreach (var (_, file) in received)
                await receiver.DiscardAsync(file);
            throw;
        }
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
