using DSC.Application.Interfaces;
using DSC.Application.Queries;
using DSC.Domain.Entities;
using DSC.Domain.Exceptions;
using DSC.Domain.Repositories;
using DSC.Domain.Services;

namespace DSC.Application.Commands;

/// <summary>Lo propio del primer envío: confirmar la rama con sus fechas clave y asignar revisor.</summary>
public class FirstSubmissionStep(
    IReviewCommissionRepository commission,
    IReviewerAssigner reviewers,
    LeaderBranchResolver branches,
    KeyDateRules rules
)
{
    /// <summary>Elegir revisor exige la Comisión Revisora bloqueada, siempre antes que el cuadernillo.</summary>
    public Task LockCommissionAsync(CancellationToken cancellationToken) =>
        commission.LockAsync(cancellationToken);

    public Task AssignReviewerAsync(Booklet booklet, CancellationToken cancellationToken) =>
        reviewers.AssignAsync(booklet, cancellationToken);

    /// <summary>Comprueba la rama que confirmó el asesor y la fija con sus fechas clave.</summary>
    public async Task ConfirmBranchAsync(
        Booklet booklet,
        string? confirmedBranchCode,
        DateTime nowUtc,
        CancellationToken cancellationToken
    )
    {
        var branch = await branches.GetCurrentAsync(booklet.LeaderPersonId, cancellationToken);
        if (booklet.IsBranchUpdatePending(branch.Id))
            throw new BranchUpdatePendingException();
        if (string.IsNullOrWhiteSpace(confirmedBranchCode))
            throw new RequestValidationException("Confirma la rama actual del dirigente.");
        if (confirmedBranchCode != branch.Code)
            throw new BranchMismatchException();

        booklet.ConfirmBranch(
            branch.Id,
            KeyDateCalculator.Calculate(
                nowUtc.ToBoliviaDate(),
                booklet.TrainingLevel.Code,
                branch.Code,
                rules
            )
        );
    }
}
