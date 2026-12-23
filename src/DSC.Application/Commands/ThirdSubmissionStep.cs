using DSC.Application.Queries;
using DSC.Domain.Entities;
using DSC.Domain.Exceptions;
using DSC.Domain.Repositories;
using DSC.Domain.Services;

namespace DSC.Application.Commands;

/// <summary>Lo propio del tercer envío: cotejar los módulos que eligió el asesor.</summary>
public class ThirdSubmissionStep(IScoutLeaderRepository leaders, ModuleCheckQuery checks)
{
    /// <summary>
    /// Dos cuadernillos del mismo dirigente no pueden presentar a la vez el mismo voluntario. Se bloquea antes
    /// que el cuadernillo, como al iniciar uno.
    /// </summary>
    public Task LockLeaderAsync(long leaderPersonId, CancellationToken cancellationToken) =>
        leaders.LockLeaderAsync(leaderPersonId, cancellationToken);

    /// <exception cref="ModuleNotPresentableException">400</exception>
    public async Task<ModuleCheck> CheckAsync(
        Booklet booklet,
        IReadOnlyCollection<long> presentedModuleIds,
        CancellationToken cancellationToken
    ) => (await checks.CalculateAsync(booklet, cancellationToken)).Present(presentedModuleIds);
}
