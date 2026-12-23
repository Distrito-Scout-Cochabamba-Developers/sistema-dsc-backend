using DSC.Domain.Entities;
using DSC.Domain.Exceptions;
using DSC.Domain.Repositories;
using DSC.Domain.Services;

namespace DSC.Application.Queries;

/// <summary>Evalúa qué nivel puede iniciar un dirigente con sus niveles vigentes y sus cuadernillos.</summary>
public class BookletStartQuery(
    IScoutLeaderRepository leaders,
    ILeaderTrainingLevelRepository levels
)
{
    /// <exception cref="LeaderNotFoundException">404: la persona no es dirigente.</exception>
    public async Task<BookletStartEligibility> EvaluateAsync(
        long leaderPersonId,
        IReadOnlyList<Booklet> leaderBooklets,
        CancellationToken cancellationToken = default
    )
    {
        if (!await leaders.LeaderExistsAsync(leaderPersonId, cancellationToken))
            throw new LeaderNotFoundException();

        return BookletStartPolicy.Evaluate(
            await levels.ListByPersonAsync(leaderPersonId, cancellationToken),
            leaderBooklets.Select(booklet => new BookletProgressSnapshot(
                booklet.TrainingLevel.Code,
                booklet.Status,
                HasThirdSubmission: booklet.Submissions.Any(x =>
                    x.Number == SubmissionSlot.LastNumber
                )
            ))
        );
    }
}
