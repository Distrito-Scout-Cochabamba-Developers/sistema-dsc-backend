using DSC.Application.Authorization;
using DSC.Application.DTOs;
using DSC.Application.Interfaces;
using DSC.Application.Queries;
using DSC.Domain.Exceptions;
using DSC.Domain.Repositories;

namespace DSC.Application.Commands;

public class WithdrawTrainingLevelCommandHandler(
    ILeaderTrainingLevelRepository levels,
    IScoutLeaderRepository leaders,
    LeaderTrainingLevelsQuery query,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    TimeProvider clock
)
{
    public Task<LeaderTrainingLevelDto> HandleAsync(
        long personId,
        long id,
        WithdrawTrainingLevelDto? request,
        CancellationToken cancellationToken = default
    )
    {
        var userId = currentUser.RequireTrainingLevelGranter();

        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                await leaders.LockLeaderAsync(personId, ct);
                if (!await leaders.LeaderExistsAsync(personId, ct))
                    throw new LeaderNotFoundException();
                var level =
                    await levels.FindByIdAsync(personId, id, ct)
                    ?? throw new TrainingLevelGrantNotFoundException();
                level.Withdraw(request?.Reason, userId, clock.GetUtcNow().UtcDateTime);
                await levels.SaveChangesAsync(ct);
                return await query.GetAsync(personId, id, ct);
            },
            cancellationToken
        );
    }
}
