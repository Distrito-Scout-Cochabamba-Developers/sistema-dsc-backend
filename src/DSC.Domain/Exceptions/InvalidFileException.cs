namespace DSC.Domain.Exceptions;

/// <summary>
/// El archivo no es admisible para su propósito: extensión, Content-Type declarado y firma binaria
/// no coinciden entre sí o no están en la lista blanca. Se traduce a 400 (es una <see cref="DomainException"/>).
/// </summary>
public sealed class InvalidFileException(string message) : DomainException(message);
