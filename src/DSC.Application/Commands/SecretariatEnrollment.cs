using System.ComponentModel.DataAnnotations;
using DSC.Application.Interfaces;
using DSC.Application.Queries;
using DSC.Domain.Entities;
using DSC.Domain.Enums;
using DSC.Domain.Exceptions;
using DSC.Domain.Repositories;
using DSC.Domain.ValueObjects;

namespace DSC.Application.Commands;

/// <summary>Datos obligatorios del alta de dirigente por Secretaría.</summary>
public record NewSecretariatLeader(
    string Ci,
    string? Extension,
    string FirstName,
    string LastName,
    string Phone,
    string Email
)
{
    internal LeaderProfile ToProfile() =>
        new(FirstName.Trim(), LastName.Trim(), Phone.Trim(), Email.Trim());
}

/// <summary>Coordina identidad y cupo bajo la misma transacción.</summary>
public class SecretariatEnrollment(
    IScoutLeaderRepository people,
    IUnitOfWork unitOfWork,
    EnrollParticipantInSessionCommandHandler enrollment,
    IAccountInvitationRepository invitations
)
{
    private static CiNumber Parse(string ci, string? extension)
    {
        try
        {
            var parsed = new CiNumber(ci, extension ?? "");
            if (parsed.Number.Any(c => c is < '0' or > '9'))
                throw new DomainException("Carnet de Identidad inválido.");
            return parsed;
        }
        catch (DomainException)
        {
            throw new DomainException("Carnet de Identidad o complemento inválido.");
        }
    }

    private static CiNumber ValidateLeader(NewSecretariatLeader input)
    {
        var ci = Parse(input.Ci, input.Extension);
        if (
            string.IsNullOrWhiteSpace(input.FirstName)
            || input.FirstName.Trim().Length > 120
            || string.IsNullOrWhiteSpace(input.LastName)
            || input.LastName.Trim().Length > 120
            || string.IsNullOrWhiteSpace(input.Phone)
            || input.Phone.Trim().Length > 255
            || string.IsNullOrWhiteSpace(input.Email)
            || input.Email.Trim().Length > 150
            || !new EmailAddressAttribute().IsValid(input.Email.Trim())
        )
            throw new DomainException(
                "Nombres, apellidos, celular y correo válido son obligatorios."
            );
        return ci;
    }

    /// <summary>Promueve a dirigente a una persona con participaciones como Rover sin cuenta.</summary>
    public Task<long> PromoteAsync(
        long personId,
        NewSecretariatLeader input,
        CancellationToken cancellationToken
    )
    {
        var ci = ValidateLeader(input);
        return unitOfWork.ExecuteInTransactionAsync(
            async token =>
            {
                await people.LockCiAsync(ci.Number, token);
                return await CompleteExistingAsync(ci, personId, input, promotion: true, token);
            },
            cancellationToken
        );
    }

    /// <summary>Registra a un dirigente sin inscripción; reutiliza a la persona si ya existe sin participaciones como Rover.</summary>
    public Task<long> RegisterAsync(
        long? personId,
        NewSecretariatLeader input,
        CancellationToken cancellationToken
    )
    {
        var ci = ValidateLeader(input);
        var extension = string.IsNullOrEmpty(ci.Extension) ? null : ci.Extension;
        return unitOfWork.ExecuteInTransactionAsync(
            async token =>
            {
                await people.LockCiAsync(ci.Number, token);
                if (personId is long existing)
                    return await CompleteExistingAsync(
                        ci,
                        existing,
                        input,
                        promotion: false,
                        token
                    );
                await EnsureNewIdentityAsync(ci.Number, extension, token);
                var created = await people.CreateSecretariatLeaderAsync(
                    ci.Number,
                    extension,
                    input.ToProfile(),
                    token
                );
                return await invitations.CreatePendingAsync(created.Id, null, input.Email, token);
            },
            cancellationToken
        );
    }

    private async Task<long> CompleteExistingAsync(
        CiNumber ci,
        long personId,
        NewSecretariatLeader input,
        bool promotion,
        CancellationToken token
    )
    {
        var person = await MatchPersonAsync(ci, personId, token);
        if (person.User is not null)
            throw new LeaderRegistrationConflictException(
                LeaderRegistrationConflictReason.AccountExists
            );
        var participated = await people.LockRoverParticipationsAsync(person.Id, token);
        if (participated != promotion)
            throw new LeaderRegistrationConflictException(
                promotion
                    ? LeaderRegistrationConflictReason.NoRoverParticipation
                    : LeaderRegistrationConflictReason.PromotionRequired
            );
        await people.CompleteLeaderAsync(person.Id, input.ToProfile(), token);
        return await invitations.CreatePendingAsync(person.Id, null, input.Email, token);
    }

    private async Task<Person> MatchPersonAsync(CiNumber ci, long personId, CancellationToken token)
    {
        var extension = string.IsNullOrEmpty(ci.Extension) ? null : ci.Extension;
        var matches = await people.FindByCiAsync(ci.Number, extension, token);
        // Varias personas con el Carnet de Identidad, o ninguna con ese complemento pero sí con otros: se pide el complemento.
        if (
            matches.Count > 1
            || (
                matches.Count == 0
                && extension is not null
                && CiExtensionRule.Classify(
                    await people.ExtensionsOfCiAsync(ci.Number, token),
                    extension
                ) == CiPresence.OtherComplement
            )
        )
            throw new CiExtensionRequiredException();
        if (matches.Count != 1 || matches[0].Id != personId)
            throw new AmbiguousSecretariatCiException();
        return matches[0];
    }

    private async Task EnsureNewIdentityAsync(
        string number,
        string? extension,
        CancellationToken token
    )
    {
        switch (
            CiExtensionRule.Classify(await people.ExtensionsOfCiAsync(number, token), extension)
        )
        {
            case CiPresence.ExactMatch:
                throw new AmbiguousSecretariatCiException();
            case CiPresence.OtherComplement:
                throw new CiExtensionRequiredException();
        }
    }

    public Task<TrainingModuleEnrollment> CreateAsync(
        long sessionId,
        long operatorId,
        NewSecretariatLeader input,
        CancellationToken cancellationToken
    )
    {
        var ci = ValidateLeader(input);
        return unitOfWork.ExecuteInTransactionAsync(
            async token =>
            {
                await people.LockCiAsync(ci.Number, token);
                // Un Carnet de Identidad existente nunca se duplica ni se crea con otro complemento sin que el operador lo desambigüe.
                var extension = string.IsNullOrEmpty(ci.Extension) ? null : ci.Extension;
                await EnsureNewIdentityAsync(ci.Number, extension, token);
                var person = await people.CreateSecretariatLeaderAsync(
                    ci.Number,
                    extension,
                    input.ToProfile(),
                    token
                );
                var result = await enrollment.HandleAsync(
                    new(
                        sessionId,
                        person.Id,
                        "SECRETARIAT",
                        "Inscripción asistida por Secretaría",
                        operatorId
                    ),
                    token
                );
                // Cuenta pendiente e invitación PENDING se confirman o revierten con el perfil y la inscripción.
                await invitations.CreatePendingAsync(person.Id, result.Id, input.Email, token);
                return result;
            },
            cancellationToken
        );
    }

    /// <summary>
    /// Inscribe a una persona existente. Con Carnet de Identidad se reverifica la identidad bajo bloqueo;
    /// sin Carnet de Identidad se conserva el contrato de #157 (solo identificador de persona).
    /// </summary>
    public Task<TrainingModuleEnrollment> ExistingAsync(
        long sessionId,
        long personId,
        long operatorId,
        string? ciValue,
        string? extension,
        CancellationToken cancellationToken
    )
    {
        var ci = string.IsNullOrWhiteSpace(ciValue) ? null : Parse(ciValue, extension);
        return unitOfWork.ExecuteInTransactionAsync(
            async token =>
            {
                if (ci is not null)
                {
                    await people.LockCiAsync(ci.Number, token);
                    await MatchPersonAsync(ci, personId, token);
                }
                var person = await people.GetByIdAsync(personId, token);
                if (person is null)
                    throw new KeyNotFoundException();
                if (!FormationConditionCodes.IsKnown(person.FormationCondition))
                    throw new DomainException(
                        "La condición de formación de la persona no está registrada."
                    );
                return await enrollment.HandleAsync(
                    new(
                        sessionId,
                        personId,
                        "SECRETARIAT",
                        "Inscripción asistida por Secretaría",
                        operatorId
                    ),
                    token
                );
            },
            cancellationToken
        );
    }
}
