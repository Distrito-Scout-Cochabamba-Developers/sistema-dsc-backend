using DSC.Application.Authorization;

namespace DSC.Application.Files;

public interface IFileAccessRule
{
    Task<bool> CanReadAsync(
        StoredFile file,
        IResourceAccessGuard access,
        CancellationToken cancellationToken = default
    );
}

public sealed class UploaderOrPrivilegedRolesAccessRule(
    IReadOnlyCollection<string>? privilegedRoles = null
) : IFileAccessRule
{
    public static readonly UploaderOrPrivilegedRolesAccessRule Default = new();

    private readonly string[] privilegedRoles = [.. privilegedRoles ?? FileAccessRoles.Privileged];

    public Task<bool> CanReadAsync(
        StoredFile file,
        IResourceAccessGuard access,
        CancellationToken cancellationToken = default
    ) => Task.FromResult(access.CanAccess(file.UploadedByPersonId, privilegedRoles));
}
