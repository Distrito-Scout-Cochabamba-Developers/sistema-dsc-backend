using DSC.Domain.Entities;
using DSC.Domain.Repositories;

namespace DSC.Application.Commands;

internal static class ReviewerHandover
{
    /// <summary>Quien llama ya aplicó al cuadernillo la salida del revisor anterior, según su causa.</summary>
    public static async Task<T> SaveReleaseThenAssignAsync<T>(
        this IBookletRepository booklets,
        Func<CancellationToken, Task<T>> assignNext,
        CancellationToken cancellationToken
    )
        where T : ReviewAssignment?
    {
        // Antes del alta: el índice único solo admite una asignación vigente y la elección cuenta la carga guardada.
        await booklets.SaveChangesAsync(cancellationToken);
        var assignment = await assignNext(cancellationToken);
        if (assignment is not null)
            await booklets.SaveChangesAsync(cancellationToken);
        return assignment;
    }

    public static Task<ReviewAssignment> SaveReleaseThenAssignAsync(
        this IBookletRepository booklets,
        Func<ReviewAssignment> assignNext,
        CancellationToken cancellationToken
    ) => booklets.SaveReleaseThenAssignAsync(_ => Task.FromResult(assignNext()), cancellationToken);
}
