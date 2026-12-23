using DSC.UnitTests.Application;

namespace DSC.UnitTests.Acceptance;

/// <summary>Historia 4.3 (#69). El primer envío es del 06/03/2027.</summary>
[Trait("Category", "Acceptance")]
[Collection("Training requirements PostgreSQL 6")]
public class KeyDatesAcceptanceTests(RequirementsPostgres postgres)
    : ReviewerAcceptanceHost(postgres)
{
    [Fact(DisplayName = "Escenario 1: IM I-II en Lobatos")]
    public Task Scenario1_FirstLevelInCubs() =>
        AssertKeyDatesAsync(
            "IM I-II",
            "CUBS",
            "2027-01-30",
            "2027-04-17",
            "2027-05-08",
            "2028-01-30"
        );

    [Fact(DisplayName = "Escenario 2: IM I-II en Rovers")]
    public Task Scenario2_FirstLevelInRovers() =>
        AssertKeyDatesAsync(
            "IM I-II",
            "ROVERS",
            "2027-01-16",
            "2027-04-03",
            "2027-04-24",
            "2028-01-16"
        );

    [Fact(DisplayName = "Escenario 3: IM III")]
    public async Task Scenario3_SecondLevelInCubsCountsTwoCycles()
    {
        await GrantAsync(ana, "IM I-II");
        await AssertKeyDatesAsync(
            "IM III",
            "CUBS",
            "2026-11-07",
            "2027-04-17",
            "2027-05-08",
            "2027-11-07"
        );
    }

    [Fact(DisplayName = "Escenario 4: Antes del primer envío")]
    public async Task Scenario4_BeforeTheFirstSubmissionThereAreRulesButNoDates()
    {
        var booklet = await AdvisedBookletAsync();

        Assert.Null(booklet.KeyDates);
        Assert.Equal(new DeadlineRulesItem(6, null, 12, 1, 21, 1), booklet.DeadlineRules);
    }

    [Fact(DisplayName = "Escenario 5: Fecha vencida")]
    public async Task Scenario5_AnExpiredDateAllowsTheSecondSubmissionAndStaysOverdue()
    {
        var (booklet, first) = await FirstUnderReviewAsync();
        await ReviewedAsync(first);
        now = new(2027, 5, 9, 15, 0, 0, TimeSpan.Zero);
        Assert.Equal(
            new KeyDateItem("2027-05-08", "OVERDUE", true),
            (await BookletAsync(booklet.Id)).KeyDates!.SecondSubmission
        );

        var second = await SubmittedAsync(booklet.Id, number: 2);

        Assert.Equal((2, "UNDER_REVIEW"), (second.Number, second.Status));
        Assert.Equal(
            new KeyDateItem("2027-05-08", "MET", true),
            (await BookletAsync(booklet.Id)).KeyDates!.SecondSubmission
        );
    }

    [Fact(DisplayName = "Escenario 6: Recordatorio")]
    public async Task Scenario6_SevenDaysBeforeLeaderAndAdvisorAreReminded()
    {
        const string dueSoon = "KEY_DATE_DUE_SOON";
        var booklet = await SubmittedBookletAsync();
        await RunDailyAlertsAsync(new(2027, 4, 9));
        Assert.Empty(await NotificationsAsync(ana, dueSoon));
        Assert.Empty(await NotificationsAsync(beto, dueSoon));

        await RunDailyAlertsAsync(new(2027, 4, 10));

        foreach (var personId in new[] { ana, beto })
        {
            var reminder = Assert.Single(await NotificationsAsync(personId, dueSoon));
            Assert.Contains("17/04/2027", reminder.Text);
            Assert.Equal($"/formacion/cuadernillo/{booklet.Id}/envios", reminder.Link);
        }
    }

    private async Task AssertKeyDatesAsync(
        string level,
        string branch,
        string start,
        string cycleEnd,
        string secondSubmission,
        string thirdSubmission
    )
    {
        var booklet = await AdvisedBookletAsync(branch);
        await SubmittedAsync(booklet.Id, branch);

        var saved = await BookletAsync(booklet.Id);
        Assert.Equal((level, branch), (saved.LevelCode, saved.Branch!.Code));
        var dates = saved.KeyDates!;
        Assert.Equal(
            (start, cycleEnd, secondSubmission, thirdSubmission),
            (
                dates.StartDate,
                dates.CycleEnd.Date,
                dates.SecondSubmission.Date,
                dates.ThirdSubmission.Date
            )
        );
    }
}
