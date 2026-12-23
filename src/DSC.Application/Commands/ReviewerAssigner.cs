using DSC.Application.Authorization;
using DSC.Application.Interfaces;
using DSC.Application.Notifications;
using DSC.Domain.Entities;
using DSC.Domain.Repositories;
using DSC.Domain.Services;

namespace DSC.Application.Commands;

/// <summary>
/// Elige al revisor de un cuadernillo y le avisa; sin candidatos, avisa a los Responsables de Formación
/// Distrital. Es el único punto de asignación y reasignación: exige la Comisión Revisora y el cuadernillo
/// bloqueados, en ese orden, dentro de la transacción de quien llama.
/// </summary>
public class ReviewerAssigner(
    IBookletRepository booklets,
    IReviewerCandidateQuery candidates,
    IRoleHolderQuery roleHolders,
    INotificationPublisher notifications,
    TimeProvider clock
) : IReviewerAssigner
{
    public Task AssignAsync(
        Booklet booklet,
        Submission submission,
        CancellationToken cancellationToken
    ) => AssignNextAsync(booklet, cancellationToken);

    /// <summary>Reemplaza al revisor vigente, si queda alguno, y asigna al siguiente candidato.</summary>
    /// <param name="actorPersonId">Quien causó el cambio.</param>
    public async Task ReassignAsync(
        Booklet booklet,
        long? actorPersonId,
        CancellationToken cancellationToken
    )
    {
        booklet.ReleaseReviewer(actorPersonId, clock.GetUtcNow().UtcDateTime);
        // Se guarda antes del alta: el índice único solo admite una asignación vigente.
        await booklets.SaveChangesAsync(cancellationToken);
        await AssignNextAsync(booklet, cancellationToken);
    }

    private async Task AssignNextAsync(Booklet booklet, CancellationToken cancellationToken)
    {
        // Copia recién leída: tras fijar la rama, el cuadernillo recibido solo tiene su identificador.
        var current = (await booklets.FindByIdAsync(booklet.Id, cancellationToken))!;
        var selected = ReviewerSelector.Select(
            new ReviewerSelectionRequest(
                current.LeaderPersonId,
                current.AcceptedAdvisorPersonId,
                await candidates.GetCurrentScoutGroupIdAsync(
                    current.LeaderPersonId,
                    cancellationToken
                ),
                current.Branch!.Code,
                current.RejectedByPersonIds
            ),
            await candidates.ListAsync(cancellationToken),
            Random.Shared
        );
        if (selected is null)
        {
            await notifications.PublishAsync(
                ReviewAssignmentNotifications.NoReviewerAvailable(current),
                await roleHolders.ListActivePersonIdsAsync(
                    SystemRoles.DistrictTrainingManager,
                    clock.GetBoliviaToday(),
                    cancellationToken
                ),
                cancellationToken
            );
            return;
        }

        var assignment = booklet.AssignReviewer(selected.PersonId, clock.GetUtcNow().UtcDateTime);
        await booklets.SaveChangesAsync(cancellationToken);
        await notifications.PublishAsync(
            ReviewAssignmentNotifications.Assigned(current, assignment.Id),
            [selected.PersonId],
            cancellationToken
        );
    }
}
