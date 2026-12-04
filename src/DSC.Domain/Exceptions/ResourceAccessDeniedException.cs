namespace DSC.Domain.Exceptions;

/// <summary>
/// El usuario actual no es el dueño del recurso ni tiene un rol privilegiado. Se mapea a 403 con
/// el <c>type</c> estable <c>urn:dsc:authorization:forbidden</c>. El mensaje es fijo: no incluye
/// datos del recurso ni de su dueño.
/// </summary>
public sealed class ResourceAccessDeniedException()
    : Exception("No tienes permiso para acceder a este recurso.");
