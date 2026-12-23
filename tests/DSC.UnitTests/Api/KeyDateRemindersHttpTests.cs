using DSC.Api.BackgroundJobs;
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

    protected override void Configure(WebApplicationBuilder builder)
    {
        base.Configure(builder);
        builder.Services.AddSingleton(sp =>
            ActivatorUtilities.CreateInstance<DailyAlertRunner>(sp, builder.Services)
        );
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
        await SetSubmissionStatusAsync("OBSERVED");
        await SubmittedAsync(booklet.Id, number: 2);
        await SetSubmissionStatusAsync("OBSERVED");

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

    private async Task<BookletItem> BookletWithFirstSubmissionAsync()
    {
        var booklet = await AdvisedBookletAsync();
        await SubmittedAsync(booklet.Id);
        return booklet;
    }

    /// <summary>Corre el proceso diario a las 06:00 de Bolivia.</summary>
    private Task RunOnAsync(DateOnly day)
    {
        now = new(day.ToDateTime(new TimeOnly(10, 0)), TimeSpan.Zero);
        return app.Services.GetRequiredService<DailyAlertRunner>().RunAsync(CancellationToken.None);
    }

    private async Task<NotificationItem[]> RemindersAsync(long personId) =>
        (await NotificationsAsync(personId)).Where(x => x.Type is DueSoon or Overdue).ToArray();

    private async Task<string[]> ReminderTypesAsync(long personId) =>
        (await RemindersAsync(personId)).Select(x => x.Type).ToArray();
}
