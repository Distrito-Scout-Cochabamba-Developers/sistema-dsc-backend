using DSC.Application.Interfaces;
using DSC.Domain.Exceptions;
using DSC.Domain.Repositories;

namespace DSC.Application.Commands;

/// <summary>El asesor vigente retira el aviso de rama incorrecta; sin aviso, no cambia nada.</summary>
public class WithdrawIncorrectBranchCommandHandler(
    IBookletRepository booklets,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser
)
{
    public Task HandleAsync(long bookletId, CancellationToken cancellationToken = default)
    {
        var advisorId = currentUser.PersonId ?? throw new ResourceAccessDeniedException();
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var booklet =
                    await booklets.FindByIdForUpdateAsync(bookletId, ct)
                    ?? throw new BookletNotFoundException();
                if (!booklet.IsAdvisedBy(advisorId))
                    throw new ResourceAccessDeniedException();

                booklet.ClearRejectedBranch();
                await booklets.SaveChangesAsync(ct);
                return true;
            },
            cancellationToken
        );
    }
}
