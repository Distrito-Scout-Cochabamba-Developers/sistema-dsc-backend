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

    public async Task<IReadOnlyList<Notification>?> ListByRecipientAsync(
        long personId,
        int limit,
        long? beforeId,
        CancellationToken cancellationToken
    )
    {
        var mine = dbContext
            .Notifications.AsNoTracking()
            .Where(x => x.RecipientPersonId == personId);
        if (beforeId is not null)
        {
            var cursor = await mine.Where(x => x.Id == beforeId)
                .Select(x => (DateTime?)x.CreatedAt)
                .SingleOrDefaultAsync(cancellationToken);
            if (cursor is null)
                return null;
            mine = mine.Where(x =>
                x.CreatedAt < cursor || (x.CreatedAt == cursor && x.Id < beforeId)
            );
        }

        return await mine.OrderByDescending(x => x.CreatedAt)
            .ThenByDescending(x => x.Id)
            .Take(limit)
            .ToListAsync(cancellationToken);
    }

    public Task<int> CountUnreadAsync(long personId, CancellationToken cancellationToken) =>
        dbContext.Notifications.CountAsync(
            x => x.RecipientPersonId == personId && x.ReadAt == null,
            cancellationToken
        );

    public async Task<bool> MarkAsReadAsync(
        long id,
        long personId,
        DateTime readAtUtc,
        CancellationToken cancellationToken
    )
    {
        var mine = dbContext.Notifications.Where(x =>
            x.Id == id && x.RecipientPersonId == personId
        );
        if (!dbContext.Database.IsNpgsql())
        {
            var notification = await mine.SingleOrDefaultAsync(cancellationToken);
            notification?.MarkAsRead(readAtUtc);
            await dbContext.SaveChangesAsync(cancellationToken);
            return notification is not null;
        }

        var updated = await mine.Where(x => x.ReadAt == null)
            .ExecuteUpdateAsync(x => x.SetProperty(n => n.ReadAt, readAtUtc), cancellationToken);
        return updated > 0 || await mine.AnyAsync(cancellationToken);
    }
}
