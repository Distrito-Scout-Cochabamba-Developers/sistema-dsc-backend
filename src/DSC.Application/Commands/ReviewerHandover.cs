using DSC.Domain.Entities;
using DSC.Domain.Repositories;

namespace DSC.Application.Commands;

internal static class ReviewerHandover
{
    /// <summary>
    /// Guarda la salida del revisor anterior, que quien llama ya aplicó según su causa, y después la asignación que
    /// cree <paramref name="assignNext"/>, si crea alguna.
    /// </summary>
    public static async Task<ReviewAssignment?> SaveHandoverAsync(
        this IBookletRepository booklets,
        Func<CancellationToken, Task<ReviewAssignment?>> assignNext,
        CancellationToken cancellationToken
    )
    {
        // Antes del alta: el índice único solo admite una asignación vigente y la elección cuenta la carga guardada.
        await booklets.SaveChangesAsync(cancellationToken);
        var assignment = await assignNext(cancellationToken);
        if (assignment is not null)
            await booklets.SaveChangesAsync(cancellationToken);
        return assignment;
    }
}
