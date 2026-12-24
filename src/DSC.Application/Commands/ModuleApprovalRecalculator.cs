using DSC.Domain.Entities;
using DSC.Domain.Repositories;
using DSC.Domain.Services;

namespace DSC.Application.Commands;

/// <summary>
/// Vuelve a evaluar los módulos de los inscritos de una programación. Debe invocarse dentro de la
/// transacción que bloquea la programación y con los cambios de asistencia o de sesiones ya guardados.
/// </summary>
public class ModuleApprovalRecalculator(IAttendanceListRepository repository)
{
    public async Task RecalculateAsync(
        long programmingId,
        DateTime evaluatedAt,
        CancellationToken cancellationToken
    )
    {
        var programming =
            await repository.FindProgrammingForEvaluationAsync(programmingId, cancellationToken)
            ?? throw new KeyNotFoundException(
                $"No se encontró ninguna programación con el id '{programmingId}'."
            );
        var results = ModuleApprovalEvaluator.EvaluateProgramming(programming);
        if (results.Count == 0)
            return;

        var approvals = (
            await repository.ListApprovalsAsync(programmingId, cancellationToken)
        ).ToDictionary(approval => approval.TrainingModuleEnrollmentId);
        foreach (var (enrollmentId, result) in results)
        {
            if (!approvals.TryGetValue(enrollmentId, out var approval))
            {
                approval = new ModuleApproval { TrainingModuleEnrollmentId = enrollmentId };
                repository.AddApproval(approval);
            }
            approval.Apply(result, evaluatedAt);
        }
        await repository.SaveChangesAsync(cancellationToken);
    }
}
