namespace DSC.Application.Files;

/// <summary>
/// Guarda y abre bytes por clave, sin conocer propósitos ni validar contenido: eso es de <see cref="FileIntake"/>.
/// </summary>
public interface IFileContentStore
{
    /// <returns>La clave asignada, que nunca deriva del nombre original.</returns>
    /// <remarks>Si la escritura falla no queda nada guardado.</remarks>
    Task<string> SaveAsync(Stream content, CancellationToken cancellationToken = default);

    /// <returns>Un stream que admite búsqueda.</returns>
    /// <exception cref="KeyNotFoundException">No hay contenido para la clave.</exception>
    Task<Stream> OpenReadAsync(string key, CancellationToken cancellationToken = default);

    /// <remarks>Falla si el contenido existe y no se puede borrar; si no existe, no hace nada.</remarks>
    Task DeleteAsync(string key, CancellationToken cancellationToken = default);
}
