using DSC.Application.Authorization;
using DSC.Application.DTOs;
using DSC.Application.Interfaces;
using DSC.Domain.Entities;
using DSC.Domain.Exceptions;
using DSC.Domain.Repositories;
using DSC.Domain.Services;

namespace DSC.Application.Commands;

/// <summary>Alta de un registro en el historial de rama del dirigente autenticado.</summary>
public class CreateBranchRecordCommandHandler(
    IBranchHistoryRepository repository,
    CurrentBranchChange branchChange,
    ICurrentUser currentUser,
    TimeProvider clock
)
{
    public Task<BranchRecordDto> HandleAsync(
        WriteBranchRecordDto request,
        CancellationToken cancellationToken = default
    )
    {
        var personId = currentUser.PersonId ?? throw new ResourceAccessDeniedException();
        return branchChange.ExecuteAsync(
            personId,
            ct => RegisterAsync(personId, request, ct),
            cancellationToken
        );
    }

    private async Task<BranchRecordDto> RegisterAsync(
        long personId,
        WriteBranchRecordDto request,
        CancellationToken cancellationToken
    )
    {
        var input = await BranchRecordInput.ResolveAsync(request, repository, cancellationToken);
        var history = await repository.ListByPersonAsync(personId, cancellationToken);

        var record = ScoutAffiliation.Register(
            personId,
            input.Group.Id,
            input.Branch.Id,
            input.Position.Id,
            input.StartDate,
            input.EndDate,
            input.IsPrimary,
            clock.GetBoliviaToday(),
            history
        );
        input.AttachTo(record);
        repository.Add(record);
        await repository.SaveChangesAsync(cancellationToken);
        return BranchRecordDto.From(record);
    }
}

/// <summary>Corrección de un registro propio del historial de rama.</summary>
public class UpdateBranchRecordCommandHandler(
    IBranchHistoryRepository repository,
    CurrentBranchChange branchChange,
    IResourceAccessGuard access,
    TimeProvider clock
)
{
    public async Task<BranchRecordDto> HandleAsync(
        long id,
        WriteBranchRecordDto request,
        CancellationToken cancellationToken = default
    )
    {
        var personId = await OwnRecord.FindOwnerAsync(id, repository, access, cancellationToken);
        return await branchChange.ExecuteAsync(
            personId,
            ct => CorrectAsync(id, request, ct),
            cancellationToken
        );
    }

    private async Task<BranchRecordDto> CorrectAsync(
        long id,
        WriteBranchRecordDto request,
        CancellationToken cancellationToken
    )
    {
        var record = (await repository.FindAsync(id, cancellationToken))!;
        var input = await BranchRecordInput.ResolveAsync(request, repository, cancellationToken);
        var history = await repository.ListByPersonAsync(record.PersonId, cancellationToken);

        record.Correct(
            input.Group.Id,
            input.Branch.Id,
            input.Position.Id,
            input.StartDate,
            input.EndDate,
            input.IsPrimary,
            clock.GetBoliviaToday(),
            history
        );
        input.AttachTo(record);
        await repository.SaveChangesAsync(cancellationToken);
        return BranchRecordDto.From(record);
    }
}

/// <summary>Cierre de un registro propio; cambiar de rama es cerrar el vigente y crear otro.</summary>
public class CloseBranchRecordCommandHandler(
    IBranchHistoryRepository repository,
    CurrentBranchChange branchChange,
    IResourceAccessGuard access,
    TimeProvider clock
)
{
    public async Task<BranchRecordDto> HandleAsync(
        long id,
        CloseBranchRecordDto request,
        CancellationToken cancellationToken = default
    )
    {
        var personId = await OwnRecord.FindOwnerAsync(id, repository, access, cancellationToken);
        if (request?.EndDate is not { } endDate)
            throw new RequestValidationException("La fecha de fin es obligatoria.");
        return await branchChange.ExecuteAsync(
            personId,
            ct => CloseAsync(id, endDate, ct),
            cancellationToken
        );
    }

    private async Task<BranchRecordDto> CloseAsync(
        long id,
        DateOnly endDate,
        CancellationToken cancellationToken
    )
    {
        var record = (await repository.FindAsync(id, cancellationToken))!;
        record.Close(endDate, clock.GetBoliviaToday());
        await repository.SaveChangesAsync(cancellationToken);
        return BranchRecordDto.From(record);
    }
}

internal static class OwnRecord
{
    /// <exception cref="KeyNotFoundException">404</exception>
    /// <exception cref="ResourceAccessDeniedException">403 si el registro es de otra persona.</exception>
    public static async Task<long> FindOwnerAsync(
        long id,
        IBranchHistoryRepository repository,
        IResourceAccessGuard access,
        CancellationToken cancellationToken
    )
    {
        var personId =
            await repository.FindPersonIdAsync(id, cancellationToken)
            ?? throw new KeyNotFoundException("No se encontró el registro del historial de rama.");
        access.EnsureCanAccess(personId);
        return personId;
    }
}

internal sealed record BranchRecordInput(
    ScoutGroup Group,
    Branch Branch,
    ScoutPosition Position,
    DateOnly StartDate,
    DateOnly? EndDate,
    bool IsPrimary
)
{
    public static async Task<BranchRecordInput> ResolveAsync(
        WriteBranchRecordDto? request,
        IBranchHistoryRepository repository,
        CancellationToken cancellationToken
    )
    {
        if (
            request?.ScoutGroupId is not { } groupId
            || string.IsNullOrWhiteSpace(request.BranchCode)
            || request.PositionId is not { } positionId
            || request.StartDate is not { } startDate
            || request.IsPrimary is not { } isPrimary
        )
            throw new RequestValidationException(
                "Grupo scout, rama, cargo, fecha de inicio y si es principal son obligatorios."
            );

        var group =
            await repository.FindScoutGroupAsync(groupId, cancellationToken)
            ?? throw new RequestValidationException("El grupo scout no existe.");
        var branch =
            await repository.FindBranchByCodeAsync(
                request.BranchCode.Trim().ToUpperInvariant(),
                cancellationToken
            ) ?? throw new RequestValidationException("La rama no existe.");
        var position =
            await repository.FindScoutPositionAsync(positionId, cancellationToken)
            ?? throw new RequestValidationException("El cargo no existe.");

        return new BranchRecordInput(
            group,
            branch,
            position,
            startDate,
            request.EndDate,
            isPrimary
        );
    }

    public void AttachTo(ScoutAffiliation record)
    {
        record.ScoutGroup = Group;
        record.Branch = Branch;
        record.ScoutPosition = Position;
    }
}
