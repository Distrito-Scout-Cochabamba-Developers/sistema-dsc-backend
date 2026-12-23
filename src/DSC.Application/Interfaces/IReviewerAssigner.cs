using DSC.Domain.Entities;

namespace DSC.Application.Interfaces;

/// <summary>
/// Asigna el revisor de un cuadernillo al hacer su primer envío. Se llama dentro de la transacción del envío, ya
/// guardado, con la Comisión Revisora y el cuadernillo bloqueados en ese orden: no debe volver a bloquear la
/// comisión ni abrir otra transacción. Si lanza, el envío completo se revierte.
/// </summary>
public interface IReviewerAssigner
{
    Task AssignAsync(Booklet booklet, Submission submission, CancellationToken cancellationToken);
}

/// <summary>Provisional hasta #265: el envío queda sin revisor.</summary>
public sealed class NoReviewerAssigner : IReviewerAssigner
{
    public Task AssignAsync(
        Booklet booklet,
        Submission submission,
        CancellationToken cancellationToken
    ) => Task.CompletedTask;
}
