namespace DSC.Domain.Exceptions;

/// <summary>
/// El archivo supera el límite configurado por archivo. Hereda de <see cref="DomainException"/> (400 por
/// defecto); la capa HTTP debe mapearlo a 413 (Problem Details) usando <see cref="MaxFileSizeBytes"/>.
/// </summary>
public sealed class FileTooLargeException(long maxFileSizeBytes)
    : DomainException(
        $"El archivo supera el tamaño máximo permitido de {maxFileSizeBytes / (1024 * 1024)} MB."
    )
{
    public long MaxFileSizeBytes { get; } = maxFileSizeBytes;
}
