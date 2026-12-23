using DSC.Application.DTOs;
using DSC.Application.Notifications;

namespace DSC.Application.Commands;

public class AcceptAdvisoryCommandHandler(AdvisoryTransition transition)
{
    public Task<AdvisoryDto> HandleAsync(long id, CancellationToken cancellationToken = default) =>
        transition.ExecuteAsync(
            id,
            (advisory, actorId, now) => advisory.Accept(actorId, now),
            (advisory, _) => AdvisoryNotifications.Accepted(advisory),
            cancellationToken
        );
}

public class RejectAdvisoryCommandHandler(AdvisoryTransition transition)
{
    public Task<AdvisoryDto> HandleAsync(long id, CancellationToken cancellationToken = default) =>
        transition.ExecuteAsync(
            id,
            (advisory, actorId, now) => advisory.Reject(actorId, now),
            (advisory, _) => AdvisoryNotifications.Rejected(advisory),
            cancellationToken
        );
}

public class TerminateAdvisoryCommandHandler(AdvisoryTransition transition)
{
    public Task<AdvisoryDto> HandleAsync(
        long id,
        TerminateAdvisoryDto? request,
        CancellationToken cancellationToken = default
    ) =>
        transition.ExecuteAsync(
            id,
            (advisory, actorId, now) => advisory.Terminate(actorId, now, request?.Reason),
            (advisory, actorId) =>
                actorId == advisory.Booklet.LeaderPersonId
                    ? AdvisoryNotifications.TerminatedByLeader(advisory)
                    : AdvisoryNotifications.TerminatedByAdvisor(advisory),
            cancellationToken
        );
}
