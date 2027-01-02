using DSC.Application.Authorization;
using DSC.Application.DTOs;
using DSC.Application.Files;
using DSC.Application.Interfaces;
using DSC.Application.Queries;
using DSC.Domain.Entities;
using DSC.Domain.Enums;
using DSC.Domain.Exceptions;
using DSC.Domain.Repositories;
using DSC.Domain.Services;

namespace DSC.Application.Commands;

/// <summary>Registra a mano un nivel de formación que el dirigente ya obtuvo.</summary>
public class RegisterTrainingLevelCommandHandler(
    ILeaderTrainingLevelRepository repository,
    ITrainingLevelRepository trainingLevels,
    IScoutLeaderRepository leaders,
    IFileStorage files,
    LeaderTrainingLevelsQuery query,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    TimeProvider clock
)
{
    public async Task<LeaderTrainingLevelDto> HandleAsync(
        long personId,
        RegisterTrainingLevelDto request,
        CancellationToken cancellationToken = default
    )
    {
        if (!TrainingLevelGrantRoles.All.Any(currentUser.IsInRole))
            throw new ResourceAccessDeniedException();
        var userId = currentUser.Id ?? throw new ResourceAccessDeniedException();
        if (!await leaders.LeaderExistsAsync(personId, cancellationToken))
            throw new LeaderNotFoundException();
        if (string.IsNullOrWhiteSpace(request.LevelCode) || request.GrantedOn is not { } grantedOn)
            throw new RequestValidationException(
                "El nivel y la fecha de obtención son obligatorios."
            );
        var trainingLevel = await trainingLevels.GetByCodeAsync(
            request.LevelCode,
            cancellationToken
        );
        if (trainingLevel is not { IsActive: true })
            throw new TrainingLevelNotFoundException();
        if (request.CertificateFileId is { } certificateId)
        {
            var certificate = await files.FindAsync(certificateId, cancellationToken);
            if (
                certificate is null
                || certificate.Purpose != TrainingLevelCertificate.PurposeCode
                || certificate.UploadedByUserId != userId
            )
                throw new InvalidTrainingLevelCertificateException();
        }

        var id = await unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                // La confirmación de nivel toma el mismo bloqueo antes de comprobar el nivel vigente.
                await leaders.LockLeaderAsync(personId, ct);
                var current = await repository.FindCurrentAsync(personId, trainingLevel.Id, ct);
                var level = ScoutLeaderTrainingLevel.Grant(
                    personId,
                    trainingLevel.Id,
                    TrainingLevelOrigin.ManualRegistration,
                    grantedOn,
                    userId,
                    clock.GetUtcNow().UtcDateTime,
                    request.CertificateFileId,
                    notes: null,
                    clock.GetBoliviaToday(),
                    current is null ? [] : [current]
                );
                repository.Add(level);
                await repository.SaveChangesAsync(ct);
                return level.Id;
            },
            cancellationToken
        );
        return (await query.ListAsync(personId, cancellationToken)).Single(x => x.Id == id);
    }
}
