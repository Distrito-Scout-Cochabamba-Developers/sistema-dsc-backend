using DSC.Domain.Entities;

namespace DSC.Domain.Repositories;

public interface IFileAssetRepository
{
    Task AddAsync(FileAsset file, CancellationToken cancellationToken);

    Task<FileAsset?> FindAsync(long id, CancellationToken cancellationToken);

    /// <summary>Indica si algún registro confirmado usa esa clave de almacenamiento.</summary>
    Task<bool> IsRegisteredAsync(string storagePath, CancellationToken cancellationToken);
}
