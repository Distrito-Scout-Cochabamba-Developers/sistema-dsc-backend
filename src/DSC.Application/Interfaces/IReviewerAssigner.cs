using DSC.Domain.Entities;

namespace DSC.Application.Interfaces;

/// <summary>
/// Asigna y reasigna el revisor de un cuadernillo. Se llama dentro de la transacción de quien causa el cambio,
/// con la Comisión Revisora y el cuadernillo bloqueados en ese orden: no debe volver a bloquear la comisión ni
/// abrir otra transacción. Si lanza, la operación completa se revierte.
/// </summary>
public interface IReviewerAssigner
{
    /// <summary>Asigna al hacer el primer envío, ya guardado.</summary>
    Task AssignAsync(Booklet booklet, Submission submission, CancellationToken cancellationToken);

    /// <summary>Reemplaza al revisor vigente, si queda alguno, y asigna al siguiente candidato.</summary>
    /// <param name="actorPersonId">Quien causó el cambio.</param>
    Task ReassignAsync(Booklet booklet, long? actorPersonId, CancellationToken cancellationToken);
}
