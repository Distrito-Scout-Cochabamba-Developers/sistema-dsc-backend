using DSC.Application.Authorization;
using DSC.Application.Interfaces;

namespace DSC.Application.Files;

/// <summary>
/// Regla de acceso a la descarga de los archivos de un propósito. La define cada propósito al registrarse;
/// quien sirve la descarga (HTTP) la consulta con <c>IFilePurposeRegistry.Get(file.Purpose).AccessRule</c>
/// y responde 403 si devuelve <c>false</c>. Almacenar o abrir un archivo NO aplica esta regla.
/// </summary>
public interface IFileAccessRule
{
    Task<bool> CanReadAsync(
        StoredFile file,
        ICurrentUser user,
        CancellationToken cancellationToken = default
    );
}

/// <summary>
/// Regla por defecto: quien subió el archivo o un usuario con un rol privilegiado
/// (<see cref="FileAccessRoles.Privileged"/> si no se indican otros).
/// </summary>
public sealed class UploaderOrPrivilegedRolesAccessRule : IFileAccessRule
{
    public static readonly UploaderOrPrivilegedRolesAccessRule Default = new();

    private readonly IReadOnlyCollection<string> privilegedRoles;

    public UploaderOrPrivilegedRolesAccessRule(
        IReadOnlyCollection<string>? privilegedRoles = null
    ) => this.privilegedRoles = privilegedRoles ?? FileAccessRoles.Privileged;

    public Task<bool> CanReadAsync(
        StoredFile file,
        ICurrentUser user,
        CancellationToken cancellationToken = default
    ) =>
        Task.FromResult(
            user.IsAuthenticated
                && (
                    (user.Id is { } id && id == file.UploadedByUserId)
                    || privilegedRoles.Any(user.IsInRole)
                )
        );
}
