using DSC.Application.Interfaces;
using DSC.Application.Notifications;
using DSC.Domain.Entities;
using DSC.Domain.Exceptions;
using DSC.Domain.Repositories;
using DSC.Domain.Services;

namespace DSC.Application.Commands;

/// <summary>Elección de Asesor Personal de Formación, común a iniciar el cuadernillo y a cambiar de asesor.</summary>
public class AdvisoryRequester(
    ILeaderTrainingLevelRepository levels,
    IAdvisoryRepository advisories,
    INotificationPublisher notifications
)
{
    /// <exception cref="RequestValidationException">400: no se indicó el asesor.</exception>
    /// <exception cref="SelfAdvisoryNotAllowedException">400</exception>
    /// <exception cref="TrainingAdvisorNotEligibleException">400</exception>
    public async Task<long> EnsureEligibleAsync(
        long? advisorPersonId,
        long leaderPersonId,
        CancellationToken cancellationToken
    )
    {
        if (advisorPersonId is not { } advisorId)
            throw new RequestValidationException("Elige un Asesor Personal de Formación.");
        if (advisorId == leaderPersonId)
            throw new SelfAdvisoryNotAllowedException();
        if (
            !TrainingAdvisorEligibility.IsEligible(
                advisorId,
                await levels.ListByPersonAsync(advisorId, cancellationToken)
            )
        )
            throw new TrainingAdvisorNotEligibleException();
        return advisorId;
    }

    /// <summary>Avisa al asesor y devuelve la solicitud ya guardada, con sus personas y nivel.</summary>
    public async Task<Advisory> NotifyAsync(long advisoryId, CancellationToken cancellationToken)
    {
        var advisory = (await advisories.FindByIdAsync(advisoryId, cancellationToken))!;
        await notifications.PublishAsync(
            AdvisoryNotifications.Requested(advisory),
            [advisory.AdvisorPersonId],
            cancellationToken
        );
        return advisory;
    }
}
