using DSC.Application.Interfaces;
using DSC.Domain.Repositories;

namespace DSC.Application.Commands;

/// <summary>
/// Ejecuta un cambio del historial de rama en una transacción y, si cambia la rama actual del dirigente, borra
/// el aviso de rama incorrecta de sus cuadernillos.
/// </summary>
public class CurrentBranchChange(
    IBookletRepository booklets,
    ILeaderBranchQuery branches,
    IUnitOfWork unitOfWork
)
{
    /// <param name="change">Guarda el cambio del historial de <paramref name="personId"/>.</param>
    public Task<TResult> ExecuteAsync<TResult>(
        long personId,
        Func<CancellationToken, Task<TResult>> change,
        CancellationToken cancellationToken
    ) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                // Se bloquean antes de leer la rama: un aviso simultáneo ve la rama de antes o la de después.
                var bookletIds = (await booklets.ListByLeaderAsync(personId, ct))
                    .Where(x => x.IsActive && x.BranchId is null)
                    .Select(x => x.Id)
                    .Order()
                    .ToArray();
                await booklets.LockManyForUpdateAsync(bookletIds, ct);

                var before = await branches.GetCurrentBranchAsync(personId, ct);
                var result = await change(ct);
                var after = await branches.GetCurrentBranchAsync(personId, ct);
                if (before?.Code != after?.Code)
                    await ReleaseAsync(bookletIds, ct);
                return result;
            },
            cancellationToken
        );

    private async Task ReleaseAsync(
        IEnumerable<long> bookletIds,
        CancellationToken cancellationToken
    )
    {
        foreach (var id in bookletIds)
            (await booklets.FindByIdForUpdateAsync(id, cancellationToken))!.ClearRejectedBranch();
        await booklets.SaveChangesAsync(cancellationToken);
    }
}
