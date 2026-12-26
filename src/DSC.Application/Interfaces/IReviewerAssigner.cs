using DSC.Domain.Entities;

namespace DSC.Application.Interfaces;

/// <summary>
/// Asigna y sustituye al revisor de un cuadernillo, con una entrada por causa. Se llama dentro de la transacción de
/// quien causa el cambio, con la Comisión Revisora bloqueada antes que cualquier cuadernillo: no vuelve a bloquear la
/// comisión ni abre otra transacción. Si lanza, la operación completa se revierte.
/// </summary>
public interface IReviewerAssigner
{
    /// <summary>Asigna al hacer el primer envío, ya guardado y con el cuadernillo bloqueado.</summary>
    Task AssignAsync(Booklet booklet, CancellationToken cancellationToken);

    /// <summary>Guarda el rechazo ya aplicado al cuadernillo bloqueado y asigna al siguiente candidato.</summary>
    Task ReassignAfterRejectionAsync(Booklet booklet, CancellationToken cancellationToken);

    /// <summary>
    /// Bloquea y relee el cuadernillo, y sustituye a quien ya no puede revisarlo. No hace nada si dejó de ser su
    /// revisor o si ya no quedan envíos por revisar. La relectura descarta los cambios sin guardar del cuadernillo.
    /// </summary>
    /// <param name="reviewerPersonId">Quien deja de revisar.</param>
    /// <param name="actorPersonId">Quien causó el cambio, que puede ser otra persona.</param>
    Task ReplaceUnavailableAsync(
        long bookletId,
        long reviewerPersonId,
        long? actorPersonId,
        CancellationToken cancellationToken
    );
}
