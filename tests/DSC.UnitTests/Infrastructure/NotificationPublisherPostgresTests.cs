using DSC.Application;
using DSC.Application.Interfaces;
using DSC.Domain.Enums;
using DSC.Infrastructure;
using DSC.Infrastructure.Persistence;
using DSC.UnitTests.Application;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DSC.UnitTests.Infrastructure;

[Collection("Training requirements PostgreSQL 5")]
public class NotificationPublisherPostgresTests(RequirementsPostgres postgres) : IAsyncLifetime
{
    private static readonly NotificationMessage Message = new(
        NotificationTypes.CommissionInvitation,
        "Te invitaron a la Comisión Revisora.",
        "/formacion/comision-revisora/invitacion",
        "commission-invitation:1"
    );

    private RequirementsPostgres.DatabaseLease lease = null!;
    private ServiceProvider services = null!;
    private long ana;
    private long beto;

    public async Task InitializeAsync()
    {
        lease = await postgres.CreateDatabase(seed: false);
        await lease.Context.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO person (id_card, first_name, first_last_name, person_status_id)
                SELECT ci, nombre, 'Ficticia', id FROM person_status,
                    (VALUES ('9100245', 'Ana'), ('9100246', 'Beto')) AS p(ci, nombre)
                WHERE code = 'ACTIVE';
            """
        );
        ana = await PersonIdAsync("9100245");
        beto = await PersonIdAsync("9100246");
        services = new ServiceCollection()
            .AddLogging()
            .AddApplication()
            .AddInfrastructure(lease.Context.Database.GetConnectionString()!)
            .BuildServiceProvider();
    }

    public async Task DisposeAsync()
    {
        await services.DisposeAsync();
        await lease.DisposeAsync();
    }

    private Task<long> PersonIdAsync(string idCard) =>
        lease
            .Context.Database.SqlQuery<long>(
                $"SELECT id AS \"Value\" FROM person WHERE id_card = {idCard}"
            )
            .SingleAsync();

    private Task<long[]> RecipientsAsync() =>
        lease
            .Context.Notifications.AsNoTracking()
            .OrderBy(x => x.RecipientPersonId)
            .Select(x => x.RecipientPersonId)
            .ToArrayAsync();

    [Fact]
    public async Task RepeatedKey_DoesNotAbortTheAmbientTransaction()
    {
        await using var scope = services.CreateAsyncScope();
        var publisher = scope.ServiceProvider.GetRequiredService<INotificationPublisher>();
        var db = scope.ServiceProvider.GetRequiredService<ScoutDbContext>();
        await publisher.PublishAsync(Message, [ana]);

        await scope
            .ServiceProvider.GetRequiredService<IUnitOfWork>()
            .ExecuteInTransactionAsync(async ct =>
            {
                var person = await db.Persons.SingleAsync(x => x.Id == ana, ct);
                person.FirstName = "Anita";
                await publisher.PublishAsync(Message, [ana, beto], ct);
                await db.SaveChangesAsync(ct);
                return true;
            });

        Assert.Equal([ana, beto], await RecipientsAsync());
        Assert.Equal(
            "Anita",
            await lease
                .Context.Persons.Where(x => x.Id == ana)
                .Select(x => x.FirstName)
                .SingleAsync()
        );
    }

    [Fact]
    public async Task Publish_IsRolledBackWithTheAmbientTransaction()
    {
        await using var scope = services.CreateAsyncScope();
        var publisher = scope.ServiceProvider.GetRequiredService<INotificationPublisher>();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            scope
                .ServiceProvider.GetRequiredService<IUnitOfWork>()
                .ExecuteInTransactionAsync<bool>(async ct =>
                {
                    await publisher.PublishAsync(Message, [ana], ct);
                    throw new InvalidOperationException();
                })
        );

        Assert.Empty(await RecipientsAsync());
    }

    [Fact]
    public async Task SimultaneousPublications_LeaveOneNotificationPerRecipient()
    {
        await Task.WhenAll(
            Enumerable
                .Range(0, 8)
                .Select(async i =>
                {
                    await using var scope = services.CreateAsyncScope();
                    var publisher =
                        scope.ServiceProvider.GetRequiredService<INotificationPublisher>();
                    await scope
                        .ServiceProvider.GetRequiredService<IUnitOfWork>()
                        .ExecuteInTransactionAsync(async ct =>
                        {
                            await publisher.PublishAsync(
                                Message,
                                i % 2 == 0 ? [ana, beto] : [beto, ana],
                                ct
                            );
                            return true;
                        });
                })
        );

        Assert.Equal([ana, beto], await RecipientsAsync());
    }
}
