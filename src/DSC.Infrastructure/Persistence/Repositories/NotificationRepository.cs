using DSC.Domain.Entities;
using DSC.Domain.Repositories;
using Microsoft.EntityFrameworkCore;

namespace DSC.Infrastructure.Persistence.Repositories;

public class NotificationRepository(ScoutDbContext dbContext) : INotificationRepository
{
    public async Task AddIfAbsentAsync(
        Notification notification,
        CancellationToken cancellationToken
    )
    {
        if (!dbContext.Database.IsNpgsql())
        {
            var exists = await dbContext.Notifications.AnyAsync(
                x =>
                    x.RecipientPersonId == notification.RecipientPersonId
                    && x.EventKey == notification.EventKey,
                cancellationToken
            );
            if (exists)
                return;
            dbContext.Notifications.Add(notification);
            await dbContext.SaveChangesAsync(cancellationToken);
            return;
        }

        // ON CONFLICT en lugar de capturar la violación de unicidad: en PostgreSQL esa violación
        // abortaría la transacción ambiente de quien publica.
        await dbContext.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO notification (recipient_person_id, type, text, link, event_key, created_at)
            VALUES ({notification.RecipientPersonId}, {notification.Type}, {notification.Text},
                {notification.Link}, {notification.EventKey}, {notification.CreatedAt})
            ON CONFLICT (recipient_person_id, event_key) DO NOTHING
            """,
            cancellationToken
        );
    }

    public async Task<IReadOnlyList<Notification>> ListByRecipientAsync(
        long personId,
        int limit,
        CancellationToken cancellationToken
    ) =>
        await dbContext
            .Notifications.AsNoTracking()
            .Where(x => x.RecipientPersonId == personId)
            .OrderByDescending(x => x.CreatedAt)
            .ThenByDescending(x => x.Id)
            .Take(limit)
            .ToListAsync(cancellationToken);

    public Task<int> CountUnreadAsync(long personId, CancellationToken cancellationToken) =>
        dbContext.Notifications.CountAsync(
            x => x.RecipientPersonId == personId && x.ReadAt == null,
            cancellationToken
        );

    public Task<Notification?> FindForRecipientAsync(
        long id,
        long personId,
        CancellationToken cancellationToken
    ) =>
        dbContext.Notifications.SingleOrDefaultAsync(
            x => x.Id == id && x.RecipientPersonId == personId,
            cancellationToken
        );

    public Task SaveChangesAsync(CancellationToken cancellationToken) =>
        dbContext.SaveChangesAsync(cancellationToken);
}
