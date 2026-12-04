namespace DSC.Domain.Exceptions;

/// <summary>
/// Fechas inválidas en un registro del historial de rama: inicio o fin en el futuro, o fin anterior
/// al inicio. Se traduce a 400 con <c>type</c> <c>urn:dsc:branch-history:invalid-dates</c>.
/// </summary>
public sealed class InvalidBranchRecordDatesException(string message) : DomainException(message);
