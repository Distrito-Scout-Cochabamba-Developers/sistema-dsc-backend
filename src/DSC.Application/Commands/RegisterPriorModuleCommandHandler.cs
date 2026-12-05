using DSC.Application.Authorization;
using DSC.Application.DTOs;
using DSC.Application.Files;
using DSC.Application.Interfaces;
using DSC.Domain.Entities;
using DSC.Domain.Exceptions;
using DSC.Domain.Repositories;
using DSC.Domain.Services;

namespace DSC.Application.Commands;

public class RegisterPriorModuleCommandHandler(
    IPriorModuleRecordRepository repository,
    IFileStorage files,
    ICurrentUser currentUser,
    TimeProvider clock
)
{
    public const string ManualRegistrationOrigin = "MANUAL_REGISTRATION";

    public async Task<PriorModuleRecordDto> HandleAsync(
        long personId,
        RegisterPriorModuleDto? request,
        CancellationToken cancellationToken = default
    )
    {
        if (!PriorModuleRegistrationRoles.All.Any(currentUser.IsInRole))
            throw new ResourceAccessDeniedException();
        var userId = currentUser.Id ?? throw new ResourceAccessDeniedException();
        if (!await repository.LeaderExistsAsync(personId, cancellationToken))
            throw new LeaderNotFoundException();
        if (request?.CertificateFileId is not { } certificateId)
            throw new PriorModuleCertificateRequiredException();
        if (request is not { ModuleId: { } moduleId, ApprovalDate: { } approvalDate })
            throw new RequestValidationException(
                "El módulo y la fecha de aprobación son obligatorios."
            );
        var notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim();
        if (notes?.Length > PriorModuleRecord.NotesMaxLength)
            throw new RequestValidationException(
                $"Las notas admiten hasta {PriorModuleRecord.NotesMaxLength} caracteres."
            );
        if (approvalDate > clock.GetBoliviaToday())
            throw new ApprovalDateInFutureException();
        if (!await repository.ModuleExistsAsync(moduleId, cancellationToken))
            throw new PriorModuleNotFoundException();
        var certificate = await files.FindAsync(certificateId, cancellationToken);
        if (
            certificate is null
            || certificate.Purpose != PriorModuleCertificate.PurposeCode
            || certificate.UploadedByUserId != userId
        )
            throw new InvalidPriorModuleCertificateException();
        var registrar =
            await repository.FindUserPersonAsync(userId, cancellationToken)
            ?? throw new ResourceAccessDeniedException();

        var record = new PriorModuleRecord
        {
            PersonId = personId,
            TrainingModuleId = moduleId,
            ApprovalDate = approvalDate,
            CertificateFileId = certificateId,
            Notes = notes,
            RegisteredByUserId = userId,
            RegisteredAt = clock.GetUtcNow().UtcDateTime,
        };
        await repository.AddAsync(record, cancellationToken);
        return new PriorModuleRecordDto(
            record.Id,
            record.PersonId,
            record.TrainingModuleId,
            record.ApprovalDate,
            ManualRegistrationOrigin,
            new PersonRefDto(registrar.Id, registrar.FullName),
            record.RegisteredAt,
            record.CertificateFileId
        );
    }
}
