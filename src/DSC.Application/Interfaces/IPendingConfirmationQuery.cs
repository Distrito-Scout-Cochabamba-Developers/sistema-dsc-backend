using DSC.Application.DTOs;

namespace DSC.Application.Interfaces;

public interface IPendingConfirmationQuery
{
    /// <summary>Cuadernillos con el tercer envío aprobado y el nivel sin confirmar, el más antiguo primero.</summary>
    Task<IReadOnlyList<PendingConfirmationDto>> ListAsync(
        CancellationToken cancellationToken = default
    );
}
