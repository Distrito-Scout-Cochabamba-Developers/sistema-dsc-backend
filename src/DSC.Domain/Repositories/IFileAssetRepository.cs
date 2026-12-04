using DSC.Domain.Entities;

namespace DSC.Domain.Repositories;

public interface IFileAssetRepository
{
    Task AddAsync(FileAsset file, CancellationToken cancellationToken);

    Task<FileAsset?> FindAsync(long id, CancellationToken cancellationToken);
}
