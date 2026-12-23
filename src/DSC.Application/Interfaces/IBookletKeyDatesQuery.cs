namespace DSC.Application.Interfaces;

public interface IBookletKeyDatesQuery
{
    /// <summary>
    /// Cuadernillos sin cerrar con alguna fecha clave pendiente entre <paramref name="from"/> y
    /// <paramref name="to"/>, ambas incluidas, por id ascendente. El límite de un envío ya hecho no está
    /// pendiente.
    /// </summary>
    Task<IReadOnlyList<long>> ListIdsWithPendingDatesAsync(
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken = default
    );
}
