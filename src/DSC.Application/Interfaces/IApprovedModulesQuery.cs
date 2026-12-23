using DSC.Domain.Services;

namespace DSC.Application.Interfaces;

public interface IApprovedModulesQuery
{
    /// <summary>
    /// Módulos aprobados del dirigente, repetidos si tiene varias aprobaciones, con los niveles vigentes en que
    /// se usaron y los de sus cuadernillos activos cuyo último tercer envío los incluye como voluntarios.
    /// </summary>
    Task<IReadOnlyList<ApprovedModule>> ListAsync(
        long personId,
        CancellationToken cancellationToken = default
    );
}
