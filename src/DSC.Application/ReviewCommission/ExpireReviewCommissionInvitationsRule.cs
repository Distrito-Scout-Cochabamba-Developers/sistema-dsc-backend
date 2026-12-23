using DSC.Application.Interfaces;
using DSC.Domain.Repositories;

namespace DSC.Application.ReviewCommission;

public sealed class ExpireReviewCommissionInvitationsRule(
    IUnitOfWork unitOfWork,
    IReviewCommissionRepository repository,
    TimeProvider clock
) : IDailyAlertRule
{
    public Task EvaluateAsync(DateOnly today, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var nowUtc = clock.GetUtcNow().UtcDateTime;
                var overdue = await repository.ListOverdueForUpdateAsync(nowUtc, ct);
                var expiredAny = false;
                foreach (var membership in overdue)
                    expiredAny |= membership.TryExpire(nowUtc);
                if (expiredAny)
                    await repository.SaveAsync(ct);
                return expiredAny;
            },
            cancellationToken
        );
}
