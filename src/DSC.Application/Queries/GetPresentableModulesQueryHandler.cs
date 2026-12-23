using DSC.Application.Authorization;
using DSC.Application.DTOs;
using DSC.Domain.Exceptions;
using DSC.Domain.Repositories;

namespace DSC.Application.Queries;

public class GetPresentableModulesQueryHandler(
    IBookletRepository booklets,
    ModuleCheckQuery checks,
    BookletAccess access
)
{
    public async Task<ModuleCheckDto> HandleAsync(
        long bookletId,
        CancellationToken cancellationToken = default
    )
    {
        var booklet =
            await booklets.FindByIdAsync(bookletId, cancellationToken)
            ?? throw new BookletNotFoundException();
        access.EnsureAdvisorOrSupervision(booklet);
        return ModuleCheckDto.From(
            booklet.TrainingLevel.Code,
            await checks.CalculateAsync(booklet, cancellationToken)
        );
    }
}
