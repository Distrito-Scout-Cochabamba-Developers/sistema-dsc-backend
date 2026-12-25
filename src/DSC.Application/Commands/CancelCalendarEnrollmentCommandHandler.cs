using DSC.Application.DTOs;
using DSC.Application.Interfaces;
using DSC.Domain.Exceptions;
using DSC.Domain.Repositories;

namespace DSC.Application.Commands;

public record class CancelCalendarEnrollmentCommand(long SessionId);

/// <summary>Cancela la inscripción propia de la persona autenticada y libera su cupo.</summary>
public class CancelCalendarEnrollmentCommandHandler(
    ITrainingModuleSessionRepository sessionRepository,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    TimeProvider clock
)
{
    public Task<CalendarSessionDto> HandleAsync(
        CancelCalendarEnrollmentCommand command,
        CancellationToken cancellationToken = default
    )
    {
        var personId =
            currentUser.PersonId
            ?? throw new RequestValidationException(
                "La cuenta autenticada no tiene una persona asociada."
            );

        return unitOfWork.ExecuteInTransactionAsync(
            async token =>
            {
                await sessionRepository.CancelEnrollmentAsync(command.SessionId, personId, token);
                var updated =
                    await sessionRepository.GetByIdForCalendarAsync(command.SessionId, token)
                    ?? throw new KeyNotFoundException(
                        $"No se encontró ninguna programación con el id '{command.SessionId}'."
                    );
                return CalendarSessionMapping.ToDto(updated, personId, clock.GetUtcNow());
            },
            cancellationToken
        );
    }
}
