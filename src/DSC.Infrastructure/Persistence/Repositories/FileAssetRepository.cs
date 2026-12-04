using DSC.Domain.Entities;
using DSC.Domain.Repositories;
using Microsoft.EntityFrameworkCore;

namespace DSC.Infrastructure.Persistence.Repositories;

public class FileAssetRepository(ScoutDbContext dbContext) : IFileAssetRepository
{
    public async Task AddAsync(FileAsset file, CancellationToken cancellationToken)
    {
        dbContext.Files.Add(file);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public Task<FileAsset?> FindAsync(long id, CancellationToken cancellationToken) =>
        dbContext.Files.AsNoTracking().FirstOrDefaultAsync(f => f.Id == id, cancellationToken);
}
