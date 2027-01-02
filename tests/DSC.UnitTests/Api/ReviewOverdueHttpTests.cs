using System.Net;
using DSC.Api.BackgroundJobs;
using DSC.Infrastructure.Persistence.Repositories;
using DSC.UnitTests.Application;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DSC.UnitTests.Api;

/// <summary>#292: alerta de revisiones sin terminar. El primer envío es del 06/03/2027; el plazo termina el 20.</summary>
[Collection("Training requirements PostgreSQL 3")]
public class ReviewOverdueHttpTests(RequirementsPostgres postgres)
    : ReviewAssignmentHttpHost(postgres)
{
    private const string Overdue = "REVIEW_OVERDUE";
    private const long Manager = 931;
    private const long OtherManager = 932;
    private const long Coordinator = 933;
    private static readonly DateOnly FirstOverdueDay = new(2027, 3, 21);

    private sealed record TrackedItem(long Id, string[] Alerts);

    private sealed record TrackingPanel(TrackedItem[] Items, int ReviewDays);

    protected override void Configure(WebApplicationBuilder builder)
    {
        base.Configure(builder);
        builder.Services.AddSingleton(sp =>
            ActivatorUtilities.CreateInstance<DailyAlertRunner>(sp, builder.Services)
        );
    }

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        await RoleHolderAsync(Manager, TrainingManager);
        await RoleHolderAsync(OtherManager, TrainingManager);
        await RoleHolderAsync(Coordinator, AdultsCoordinator);
    }

    [Fact]
    public async Task Scenario5_ReviewerAndEveryManagerAreAlertedOncePerVersion()
    {
        var (booklet, first) = await UnderReviewByHugoAsync();
        // 02:00 UTC del 21: en Bolivia todavía es el día 14.
        now = new(2027, 3, 21, 2, 0, 0, TimeSpan.Zero);
        await RunAsync();
        await AssertAlertsAsync(0, Hugo, Manager, OtherManager);

        await RunOnAsync(FirstOverdueDay);
        await RunOnAsync(FirstOverdueDay);
        await RunOnAsync(FirstOverdueDay.AddDays(1));

        await AssertAlertsAsync(1, Hugo, Manager, OtherManager);
        await AssertAlertsAsync(0, ana, beto, Coordinator);
        var toReviewer = Assert.Single(await NotificationsAsync(Hugo, Overdue));
        Assert.Equal($"/formacion/revisiones/{first.Id}", toReviewer.Link);
        var toManager = Assert.Single(await NotificationsAsync(Manager, Overdue));
        Assert.Equal(
            $"/formacion/cuadernillo/{booklet.Id}/envios?envio={first.Id}",
            toManager.Link
        );
        Assert.Contains("Ana Ficticia", toManager.Text);
        Assert.Contains("Hugo Ficticia", toManager.Text);
        Assert.All(
            [toReviewer, toManager],
            x => Assert.Contains("envío del cuadernillo IM I-II de Ana Ficticia", x.Text)
        );

        // Revisado deja de avisar; otra versión es otro plazo.
        await ReviewedAsync(first);
        await SubmittedAsync(booklet.Id, number: 2);
        await RunOnAsync(new(2027, 4, 5));
        await AssertAlertsAsync(1, Hugo, Manager);
        await RunOnAsync(new(2027, 4, 6));
        await AssertAlertsAsync(2, Hugo, Manager);
    }

    [Fact]
    public async Task WithoutAReviewerOnlyTheManagersAreAlerted()
    {
        var hugo = await MemberAsync(Hugo);
        await SubmittedBookletAsync();
        using (await RemoveAsync(hugo)) { }
        await RunOnAsync(FirstOverdueDay);

        await AssertAlertsAsync(0, Hugo);
        await AssertAlertsAsync(1, Manager, OtherManager);
    }

    [Fact]
    public async Task TheReplacementIsAlertedWithoutRepeatingTheManagersOrThePreviousReviewer()
    {
        var hugo = await MemberAsync(Hugo);
        await MemberAsync(Iris, "SCOUTS");
        await SubmittedBookletAsync();
        await RunOnAsync(FirstOverdueDay);
        using (await RemoveAsync(hugo)) { }

        await RunOnAsync(FirstOverdueDay.AddDays(1));

        await AssertAlertsAsync(1, Hugo, Iris, Manager, OtherManager);
    }

    [Fact]
    public async Task AManagerWhoBecomesTheReviewerIsAlertedAsReviewerButNeverTwiceTheSameDay()
    {
        var hugo = await MemberAsync(Hugo);
        await db.Database.ExecuteSqlAsync(
            $"INSERT INTO scout_leader (person_id, is_speaker_eligible) VALUES ({Manager}, false)"
        );
        await MemberAsync(Manager, "SCOUTS");
        var booklet = await SubmittedBookletAsync();
        await RunOnAsync(FirstOverdueDay);
        await AssertAlertsAsync(1, Manager);
        using (await RemoveAsync(hugo)) { }
        Assert.Equal(Manager, await ReviewerOfAsync(booklet.Id));

        await RunOnAsync(FirstOverdueDay.AddDays(1));
        await RunOnAsync(FirstOverdueDay.AddDays(2));

        var alerts = await NotificationsAsync(Manager, Overdue);
        Assert.Equal(2, alerts.Length);
        Assert.StartsWith("/formacion/cuadernillo/", alerts[0].Link);
        Assert.StartsWith("/formacion/revisiones/", alerts[1].Link);

        // Ya es el revisor cuando vence: solo recibe el aviso como revisor.
        await AnswerAsync(Manager, "accept");
        var first = await SubmissionUnderReviewAsync(booklet.Id);
        using (var response = await ReviewAsync(first.Id, "OBSERVED", (ExcelOf(first), "Texto")))
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var second = await SubmittedAsync(booklet.Id, number: 2);
        await RunOnAsync(FirstOverdueDay.AddDays(20));
        Assert.Equal(
            [$"/formacion/revisiones/{second.Id}"],
            (await NotificationsAsync(Manager, Overdue)).Skip(2).Select(x => x.Link)
        );
        await AssertAlertsAsync(2, OtherManager);
    }

    [Fact]
    public async Task TheConfiguredReviewPeriodIsTheSameForAlertsPanelAndFilter()
    {
        // Se lee al resolverla por primera vez, después de iniciar el host.
        app.Configuration["ReviewCommission:ReviewDays"] = "5";
        var (booklet, _) = await UnderReviewByHugoAsync();

        // 03:59 UTC del 12: en Bolivia todavía es el 11, último día del plazo.
        now = new(2027, 3, 12, 3, 59, 0, TimeSpan.Zero);
        await RunAsync();
        await AssertAlertsAsync(0, Hugo, Manager);
        await AssertPanelAsync(booklet.Id, overdue: false);

        now = new(2027, 3, 12, 4, 0, 0, TimeSpan.Zero);
        await RunAsync();
        await AssertAlertsAsync(1, Hugo, Manager);
        Assert.Contains("5 días", Assert.Single(await NotificationsAsync(Hugo, Overdue)).Text);
        await AssertPanelAsync(booklet.Id, overdue: true);

        async Task AssertPanelAsync(long bookletId, bool overdue)
        {
            Authenticate(Manager, TrainingManager);
            var panel = await GetAsync<TrackingPanel>($"{Booklets}/tracking");
            var filtered = await GetAsync<TrackingPanel>($"{Booklets}/tracking?alert={Overdue}");
            Assert.Equal(5, panel.ReviewDays);
            Assert.Equal(overdue ? [Overdue] : [], Assert.Single(panel.Items).Alerts);
            Assert.Equal(overdue ? [bookletId] : [], filtered.Items.Select(x => x.Id));
        }
    }

    [Theory]
    [InlineData("LEVEL_CONFIRMED")]
    [InlineData("NOT_APPROVED")]
    public async Task AClosedBookletIsNotAlerted(string status)
    {
        var (booklet, _) = await UnderReviewByHugoAsync();
        await SetBookletStatusAsync(booklet.Id, status);

        await RunOnAsync(FirstOverdueDay);

        await AssertAlertsAsync(0, Hugo, Manager);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WhatChangesWhileWaitingForTheBookletIsReadAgain(bool reviewed)
    {
        await UnderReviewByHugoAsync();
        await MemberAsync(Iris, "SCOUTS");
        await using var other = OpenDb();
        await using var transaction = await other.Database.BeginTransactionAsync();
        var bookletId = await ScalarAsync("SELECT id AS \"Value\" FROM booklet");
        await new BookletRepository(other).LockManyForUpdateAsync([bookletId]);

        var run = RunOnAsync(FirstOverdueDay);
        await db.WaitForBlockedAsync(1);
        // Lo que dejan guardado una revisión o una reasignación hechas con el cuadernillo bloqueado.
        if (reviewed)
            await ObserveSubmissionsAsync(other, Hugo);
        else
            await other.Database.ExecuteSqlAsync(
                $"UPDATE review_assignment SET reviewer_person_id = {Iris}"
            );
        await transaction.CommitAsync();
        await run;

        await AssertAlertsAsync(0, Hugo);
        await AssertAlertsAsync(reviewed ? 0 : 1, Iris, Manager);
    }

    [Fact]
    public async Task AFailingBookletDoesNotStopTheOthers()
    {
        await MemberAsync(Hugo);
        var ids = await LoadAsync(Hugo, 2);
        await db.Database.ExecuteSqlAsync(
            $"UPDATE submission SET submitted_at = '2027-03-07T02:00:00Z'"
        );
        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE FUNCTION fail_first() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                IF NEW.recipient_person_id = 932 AND NEW.link LIKE '/formacion/cuadernillo/2000/%' THEN
                    RAISE EXCEPTION 'fallo';
                END IF;
                RETURN NEW;
            END $$;
            CREATE TRIGGER fail_first BEFORE INSERT ON notification
                FOR EACH ROW EXECUTE FUNCTION fail_first();
            """
        );

        await RunOnAsync(FirstOverdueDay);

        // El fallido revierte también lo que ya había publicado, y se reintenta al día siguiente.
        await AssertAlertsAsync(1, Hugo, Manager, OtherManager);
        Assert.Contains(
            $"/formacion/cuadernillo/{ids[1]}/",
            Assert.Single(await NotificationsAsync(Manager, Overdue)).Link
        );
        await db.Database.ExecuteSqlRawAsync("DROP TRIGGER fail_first ON notification");
        await RunOnAsync(FirstOverdueDay.AddDays(1));
        await AssertAlertsAsync(2, Hugo, Manager, OtherManager);
    }

    private async Task<SubmissionItem> SubmissionUnderReviewAsync(long bookletId)
    {
        Authenticate(Manager);
        return Assert.Single(
            await GetAsync<SubmissionItem[]>($"{Booklets}/{bookletId}/submissions"),
            s => s.Status == "UNDER_REVIEW"
        );
    }

    /// <summary>Corre el proceso diario a las 06:00 de Bolivia.</summary>
    private Task RunOnAsync(DateOnly day)
    {
        now = new(day.ToDateTime(new TimeOnly(10, 0)), TimeSpan.Zero);
        return RunAsync();
    }

    private Task RunAsync() =>
        app.Services.GetRequiredService<DailyAlertRunner>().RunAsync(CancellationToken.None);

    private async Task AssertAlertsAsync(int expected, params long[] people)
    {
        foreach (var personId in people)
            Assert.Equal(expected, (await NotificationsAsync(personId, Overdue)).Length);
    }
}
