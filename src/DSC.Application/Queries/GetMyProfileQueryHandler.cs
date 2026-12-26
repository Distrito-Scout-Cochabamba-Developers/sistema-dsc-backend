using DSC.Application.DTOs;
using DSC.Application.Interfaces;
using DSC.Domain.Repositories;

namespace DSC.Application.Queries;

/// <summary>Perfil del usuario del JWT; el nombre se lee de su persona porque puede corregirse.</summary>
public class GetMyProfileQueryHandler(IUserRepository users, ICurrentUser currentUser)
{
    /// <returns>El perfil, o null si el JWT no identifica a una cuenta con persona.</returns>
    public async Task<UserProfileDto?> HandleAsync(CancellationToken cancellationToken = default)
    {
        if (currentUser.Id is not { } userId || currentUser.PersonId is not { } personId)
            return null;

        var person = await users.FindPersonAsync(userId, cancellationToken);
        return new UserProfileDto(
            userId,
            personId,
            currentUser.Username ?? string.Empty,
            currentUser.Email ?? string.Empty,
            person?.FullName ?? string.Empty,
            currentUser.Roles.ToArray()
        );
    }
}
