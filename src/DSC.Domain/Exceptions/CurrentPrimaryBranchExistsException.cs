namespace DSC.Domain.Exceptions;

/// <summary>
/// El dirigente ya tiene un registro principal vigente en su historial de rama. Se traduce a 409 con
/// <c>type</c> <c>urn:dsc:branch-history:current-primary-exists</c>.
/// </summary>
public sealed class CurrentPrimaryBranchExistsException()
    : InvalidOperationException(
        "Ya tienes un registro principal vigente. Ciérralo antes de registrar otro."
    );
