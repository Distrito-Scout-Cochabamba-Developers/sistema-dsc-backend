using DSC.Api;
using DSC.Api.BackgroundJobs;
using DSC.Application;
using DSC.Application.Interfaces;
using DSC.Domain.Entities;
using DSC.Domain.Enums;
using DSC.Infrastructure;
using DSC.Infrastructure.Persistence;
using DSC.UnitTests.Application;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DSC.UnitTests.Api;

[Collection("Training requirements PostgreSQL 6")]
public class DailyAlertRunnerPostgresTests(RequirementsPostgres postgres) : IAsyncLifetime
{
    private static readonly DateOnly AssignedOn = new(2026, 6, 1);

    private readonly MutableClock clock = new();
    private RequirementsPostgres.DatabaseLease lease = null!;
    private long reviewer;

    public async Task InitializeAsync()
    {
        lease = await postgres.CreateDatabase(seed: false);
        await lease.Context.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO person (id_card, first_name, first_last_name, person_status_id)
                SELECT '9100247', 'Ana', 'Ficticia', id FROM person_status WHERE code = 'ACTIVE';
            """
        );
        reviewer = await lease.Context.Persons.Select(x => x.Id).SingleAsync();
    }

    public async Task DisposeAsync() => await lease.DisposeAsync();

    [Fact]
    public async Task OverdueReview_IsNotifiedOnceAcrossSeveralDays()
    {
        await using var services = BuildServices(x =>
            x.AddScoped<IDailyAlertRule, OverdueReviewRule>()
        );
        var runner = services.GetRequiredService<DailyAlertRunner>();

        await RunOnAsync(runner, AssignedOn.AddDays(14));
        Assert.Equal(0, await lease.Context.Notifications.CountAsync());

        await RunOnAsync(runner, AssignedOn.AddDays(15));
        await RunOnAsync(runner, AssignedOn.AddDays(15));
        await RunOnAsync(runner, AssignedOn.AddDays(16));

        var alert = await lease.Context.Notifications.SingleAsync();
        Assert.Equal(reviewer, alert.RecipientPersonId);
        Assert.Equal(NotificationTypes.ReviewOverdue, alert.Type);
    }

    [Fact]
    public async Task FailedRule_DoesNotLeakItsPendingChangesIntoTheNextOne()
    {
        await using var services = BuildServices(x =>
            x.AddScoped<IDailyAlertRule, HalfDoneRule>().AddScoped<IDailyAlertRule, SavingRule>()
        );

        await RunOnAsync(services.GetRequiredService<DailyAlertRunner>(), AssignedOn);

        var person = await lease.Context.Persons.AsNoTracking().SingleAsync();
        Assert.Equal("Ana", person.FirstName);
        Assert.Equal("Guardada", person.FirstLastName);
    }

    private Task RunOnAsync(DailyAlertRunner runner, DateOnly boliviaDay)
    {
        clock.Now = new DateTimeOffset(
            boliviaDay.ToDateTime(new TimeOnly(6, 0)),
            TrainingModuleSession.BoliviaOffset
        );
        return runner.RunAsync(CancellationToken.None);
    }

    private ServiceProvider BuildServices(Action<IServiceCollection> addRules)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<TimeProvider>(clock);
        services
            .AddApplication()
            .AddInfrastructure(lease.Context.Database.GetConnectionString()!)
            .AddDailyAlerts();
        addRules(services);
        return services.BuildServiceProvider(validateScopes: true);
    }

    private sealed class OverdueReviewRule(ScoutDbContext db, INotificationPublisher publisher)
        : IDailyAlertRule
    {
        public async Task EvaluateAsync(DateOnly today, CancellationToken cancellationToken)
        {
            if (today <= AssignedOn.AddDays(14))
                return;
            await publisher.PublishAsync(
                new(
                    NotificationTypes.ReviewOverdue,
                    "Tienes una revisión con más de 14 días.",
                    "/formacion/revisiones",
                    "review:1:overdue"
                ),
                await db.Persons.Select(x => x.Id).ToListAsync(cancellationToken),
                cancellationToken
            );
        }
    }

    private sealed class HalfDoneRule(ScoutDbContext db) : IDailyAlertRule
    {
        public async Task EvaluateAsync(DateOnly today, CancellationToken cancellationToken)
        {
            (await db.Persons.SingleAsync(cancellationToken)).FirstName = "A medias";
            throw new InvalidOperationException("Regla rota");
        }
    }

    private sealed class SavingRule(ScoutDbContext db) : IDailyAlertRule
    {
        public async Task EvaluateAsync(DateOnly today, CancellationToken cancellationToken)
        {
            (await db.Persons.SingleAsync(cancellationToken)).FirstLastName = "Guardada";
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    private sealed class MutableClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; }

        public override DateTimeOffset GetUtcNow() => Now.ToUniversalTime();
    }
}
