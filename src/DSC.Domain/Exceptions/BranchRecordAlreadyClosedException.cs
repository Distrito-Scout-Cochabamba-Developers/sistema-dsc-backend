namespace DSC.Domain.Exceptions;

/// <summary>
/// El registro del historial de rama ya estaba cerrado. Se traduce a 409 con <c>type</c>
/// <c>urn:dsc:branch-history:already-closed</c>.
/// </summary>
public sealed class BranchRecordAlreadyClosedException()
    : InvalidOperationException("Este registro ya está cerrado.");
