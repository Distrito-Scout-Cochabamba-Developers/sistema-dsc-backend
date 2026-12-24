using System.Net;
using System.Net.Http.Json;
using DSC.Api.BackgroundJobs;
using DSC.Application.Interfaces;
using DSC.Application.Notifications;
using DSC.UnitTests.Application;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

namespace DSC.UnitTests.Api;

/// <summary>
/// El primer envío es del 06/03/2027 en Lobatos: el ciclo termina el 17/04/2027, el segundo envío vence el
/// 08/05/2027 y el tercero el 30/01/2028.
/// </summary>
[Collection("Training requirements PostgreSQL 6")]
public class KeyDateRemindersHttpTests(RequirementsPostgres postgres) : SubmissionHttpHost(postgres)
{
    private const string DueSoon = "KEY_DATE_DUE_SOON";
    private const string Overdue = "KEY_DATE_OVERDUE";

    private sealed record TrackedItem(long Id, string[] Alerts);

    private sealed record TrackingPanel(TrackedItem[] Items);

    /// <summary>Corre antes de publicar cada recordatorio.</summary>
    private Func<NotificationMessage, long, Task> beforeReminder = (_, _) => Task.CompletedTask;

    private sealed class HookedPublisher(
        KeyDateRemindersHttpTests test,
        INotificationPublisher inner
    ) : INotificationPublisher
    {
        public async Task PublishAsync(
            NotificationMessage message,
            IReadOnlyCollection<long> recipientPersonIds,
            CancellationToken cancellationToken = default
        )
        {
            if (message.Type is DueSoon or Overdue)
                foreach (var personId in recipientPersonIds)
                    await test.beforeReminder(message, personId);
            await inner.PublishAsync(message, recipientPersonIds, cancellationToken);
        }
    }

    protected override void Configure(WebApplicationBuilder builder)
    {
        base.Configure(builder);
        builder.Services.AddSingleton(sp =>
            ActivatorUtilities.CreateInstance<DailyAlertRunner>(sp, builder.Services)
        );
        builder.Services.AddScoped<INotificationPublisher>(sp => new HookedPublisher(
            this,
            ActivatorUtilities.CreateInstance<NotificationPublisher>(sp)
        ));
    }

    [Fact]
    public async Task EachKeyDate_RemindsLeaderAndAdvisorOnceBeforeAndOnceAfterItExpires()
    {
        var booklet = await BookletWithFirstSubmissionAsync();
        var expected = new List<string>();

        foreach (
            var (day, added) in new (DateOnly, string?)[]
            {
                (new(2027, 4, 9), null),
                (new(2027, 4, 10), DueSoon),
                (new(2027, 4, 17), null),
                (new(2027, 4, 18), Overdue),
                (new(2027, 4, 30), null),
                (new(2027, 5, 1), DueSoon),
                (new(2027, 5, 8), null),
                (new(2027, 5, 9), Overdue),
                (new(2028, 1, 22), null),
                (new(2028, 1, 23), DueSoon),
                (new(2028, 1, 30), null),
                (new(2028, 1, 31), Overdue),
            }
        )
        {
            await RunOnAsync(day);
            await RunOnAsync(day);
            if (added is not null)
                expected.Add(added);
            Assert.Equal(expected, await ReminderTypesAsync(ana));
            Assert.Equal(expected, await ReminderTypesAsync(beto));
        }

        Assert.Empty(await RemindersAsync(Carla));
        var toAdvisor = await RemindersAsync(beto);
        Assert.All(toAdvisor, x => Assert.Contains("Ana Ficticia", x.Text));
        Assert.All(
            toAdvisor.Concat(await RemindersAsync(ana)),
            x => Assert.Equal($"/formacion/cuadernillo/{booklet.Id}/envios", x.Link)
        );
        Assert.Equal(6, toAdvisor.Select(x => x.Text).Distinct().Count());
        Assert.Contains("08/05/2027", toAdvisor[2].Text);
    }

    [Fact]
    public async Task MissedDueSoonDay_IsRemindedOnTheNextRun()
    {
        await BookletWithFirstSubmissionAsync();

        await RunOnAsync(new(2027, 4, 13));

        Assert.Equal([DueSoon], await ReminderTypesAsync(ana));
        Assert.Equal([DueSoon], await ReminderTypesAsync(beto));
    }

    [Fact]
    public async Task MissedBothDays_OnlyRemindsThatTheDateExpired()
    {
        await BookletWithFirstSubmissionAsync();

        await RunOnAsync(new(2027, 4, 20));
        await RunOnAsync(new(2027, 4, 21));

        Assert.Equal([Overdue], await ReminderTypesAsync(ana));
        Assert.Equal([Overdue], await ReminderTypesAsync(beto));
    }

    [Fact]
    public async Task DatesExpiredLongAgo_AreNotReminded()
    {
        await BookletWithFirstSubmissionAsync();

        await RunOnAsync(new(2027, 9, 1));

        Assert.Empty(await RemindersAsync(ana));
        Assert.Empty(await RemindersAsync(beto));
    }

    [Fact]
    public async Task SubmissionAlreadyMade_IsNotRemindedEvenIfObserved()
    {
        var booklet = await BookletWithFirstSubmissionAsync();
        await ObserveSubmissionsAsync(db, beto);
        await SubmittedAsync(booklet.Id, number: 2);
        await ObserveSubmissionsAsync(db, beto);

        await RunOnAsync(new(2027, 5, 1));
        await RunOnAsync(new(2027, 5, 9));
        Assert.Equal([Overdue], await ReminderTypesAsync(ana)); // Solo el fin del ciclo.

        await RunOnAsync(new(2028, 1, 23));
        Assert.Equal([Overdue, DueSoon], await ReminderTypesAsync(ana));
        Assert.Equal([Overdue, DueSoon], await ReminderTypesAsync(beto));
    }

    [Theory]
    [InlineData("LEVEL_CONFIRMED")]
    [InlineData("NOT_APPROVED")]
    public async Task ClosedBooklet_IsNotReminded(string status)
    {
        var booklet = await BookletWithFirstSubmissionAsync();
        await SetBookletStatusAsync(booklet.Id, status);

        await RunOnAsync(new(2027, 4, 10));
        await RunOnAsync(new(2027, 4, 18));

        Assert.Empty(await RemindersAsync(ana));
        Assert.Empty(await RemindersAsync(beto));
    }

    [Fact]
    public async Task OnlyTheAdvisorWithAnAcceptedAdvisoryIsReminded()
    {
        var booklet = await BookletWithFirstSubmissionAsync();
        await ActAsync(ana, booklet.Advisory!.Id, "terminate", new { });
        var requested = await RequestAsync(booklet.Id, Carla);

        await RunOnAsync(new(2027, 4, 10));
        Assert.Equal([DueSoon], await ReminderTypesAsync(ana));
        Assert.Empty(await RemindersAsync(beto));
        Assert.Empty(await RemindersAsync(Carla));

        await ActAsync(Carla, requested.Id, "accept");
        await RunOnAsync(new(2027, 4, 11));
        Assert.Equal([DueSoon], await ReminderTypesAsync(ana));
        Assert.Empty(await RemindersAsync(beto));
        Assert.Equal([DueSoon], await ReminderTypesAsync(Carla));
    }

    [Fact]
    public async Task AnAdvisoryThatEndsDuringTheRunNoLongerRemindsTheFormerAdvisor()
    {
        await BookletWithFirstSubmissionAsync();
        var second = await DorasBookletWithFirstSubmissionAsync();
        var ended = false;
        beforeReminder = async (_, _) =>
        {
            if (ended)
                return;
            ended = true;
            await ActAsync(Dora, second.Advisory!.Id, "terminate", new { });
        };

        await RunOnAsync(new(2027, 4, 10));

        Assert.Equal([DueSoon], await ReminderTypesAsync(Dora));
        Assert.Contains("Ana Ficticia", Assert.Single(await RemindersAsync(beto)).Text);
    }

    [Fact]
    public async Task AFailedReminderLeavesNoneOfItsBookletAndDoesNotStopTheOthers()
    {
        await BookletWithFirstSubmissionAsync();
        await DorasBookletWithFirstSubmissionAsync();
        beforeReminder = (message, personId) =>
            personId == beto && message.Text.Contains("Ana Ficticia")
                ? throw new InvalidOperationException("Fallo al publicar.")
                : Task.CompletedTask;

        await RunOnAsync(new(2027, 4, 10));

        Assert.Empty(await RemindersAsync(ana));
        Assert.Equal([DueSoon], await ReminderTypesAsync(Dora));
        Assert.Contains("Dora Ficticia", Assert.Single(await RemindersAsync(beto)).Text);

        beforeReminder = (_, _) => Task.CompletedTask;
        await RunOnAsync(new(2027, 4, 11));

        Assert.Equal([DueSoon], await ReminderTypesAsync(ana));
        Assert.Equal([DueSoon], await ReminderTypesAsync(Dora));
        Assert.Equal([DueSoon, DueSoon], await ReminderTypesAsync(beto));
    }

    [Fact]
    public async Task TheDayAfterInUtcIsStillTheDueDateInBolivia()
    {
        await BookletWithFirstSubmissionAsync();
        await RunOnAsync(new(2027, 4, 10));

        // 02:00 UTC del 18 de abril = 22:00 del 17, el día del vencimiento, en Bolivia.
        await RunAtAsync(new(2027, 4, 18, 2, 0, 0, TimeSpan.Zero));
        Assert.Equal([DueSoon], await ReminderTypesAsync(ana));
        Assert.Equal([DueSoon], await ReminderTypesAsync(beto));

        await RunOnAsync(new(2027, 4, 18));
        Assert.Equal([DueSoon, Overdue], await ReminderTypesAsync(ana));
    }

    [Fact]
    public async Task ASubmissionDateExpiresTheSameDayInRemindersPanelAndFilter()
    {
        var booklet = await BookletWithFirstSubmissionAsync();

        // 03:59 UTC del 9 de mayo: en Bolivia todavía es el 8, límite del segundo envío.
        await RunAtAsync(new(2027, 5, 9, 3, 59, 0, TimeSpan.Zero));
        await AssertExpiredAsync(false);

        await RunAtAsync(new(2027, 5, 9, 4, 0, 0, TimeSpan.Zero));
        await AssertExpiredAsync(true);

        async Task AssertExpiredAsync(bool expired)
        {
            var reminders = (await RemindersAsync(ana)).Where(x => x.Text.Contains("08/05/2027"));
            Assert.Equal(expired ? [DueSoon, Overdue] : [DueSoon], reminders.Select(x => x.Type));

            Authenticate(Dora, TrainingManager);
            var panel = await GetAsync<TrackingPanel>($"{Booklets}/tracking");
            var filtered = await GetAsync<TrackingPanel>($"{Booklets}/tracking?alert={Overdue}");
            Assert.Equal(expired, Assert.Single(panel.Items).Alerts.Contains(Overdue));
            Assert.Equal(expired ? [booklet.Id] : [], filtered.Items.Select(x => x.Id));
        }
    }

    /// <summary>Otro cuadernillo asesorado por Beto, con las mismas fechas y un id posterior.</summary>
    private async Task<BookletItem> DorasBookletWithFirstSubmissionAsync()
    {
        Authenticate(Dora);
        await CreateAsync(Write("CUBS"));
        using var response = await client.PostAsJsonAsync(
            MyBooklets,
            new { advisorPersonId = beto }
        );
        var booklet = await ReadAsync<BookletItem>(response, HttpStatusCode.Created);
        await ActAsync(beto, booklet.Advisory!.Id, "accept");
        await SubmittedAsync(booklet.Id);
        return booklet;
    }

    private async Task<BookletItem> BookletWithFirstSubmissionAsync()
    {
        var booklet = await AdvisedBookletAsync();
        await SubmittedAsync(booklet.Id);
        return booklet;
    }

    /// <summary>Corre el proceso diario a las 06:00 de Bolivia.</summary>
    private Task RunOnAsync(DateOnly day) =>
        RunAtAsync(new(day.ToDateTime(new TimeOnly(10, 0)), TimeSpan.Zero));

    private Task RunAtAsync(DateTimeOffset instant)
    {
        now = instant;
        return app.Services.GetRequiredService<DailyAlertRunner>().RunAsync(CancellationToken.None);
    }

    private async Task<NotificationItem[]> RemindersAsync(long personId) =>
        (await NotificationsAsync(personId)).Where(x => x.Type is DueSoon or Overdue).ToArray();

    private async Task<string[]> ReminderTypesAsync(long personId) =>
        (await RemindersAsync(personId)).Select(x => x.Type).ToArray();
}
