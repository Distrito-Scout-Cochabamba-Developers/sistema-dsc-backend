using System.Net;
using DSC.UnitTests.Application;

namespace DSC.UnitTests.Acceptance;

/// <summary>Historia 6.3 (#175).</summary>
[Trait("Category", "Acceptance")]
[Collection("Training requirements PostgreSQL")]
public class BookletTrackingAcceptanceTests(RequirementsPostgres postgres)
    : ApprovalAcceptanceHost(postgres)
{
    private sealed record GroupItem(long Id, string Name);

    private sealed record CurrentItem(
        int Number,
        int Version,
        string Status,
        int DaysSinceSubmission
    );

    private sealed record TrackedItem(
        long Id,
        PersonItem Leader,
        string LevelCode,
        BranchItem? Branch,
        GroupItem? ScoutGroup,
        PersonItem? Advisor,
        PersonItem? Reviewer,
        string Status,
        CurrentItem? CurrentSubmission,
        KeyDatesItem? KeyDates,
        string[] Alerts
    );

    private sealed record Panel(TrackedItem[] Items);

    [Fact(DisplayName = "Escenario 1: Vista general")]
    public async Task Scenario1_EveryBookletIsShownWithItsDataAndElapsedDays()
    {
        await EnrollAsync(Hugo);
        var underReview = await OtherUnderReviewAsync();
        var approved = await OtherApprovedThirdAsync();
        var confirmed = await OtherApprovedThirdAsync();
        await DecideAsync((confirmed.Id, "CONFIRM"));
        var notApproved = await OtherUnderReviewAsync("SCOUTS");
        using (var closed = await CloseAsync(notApproved.BookletId, "La práctica no concluyó."))
            Assert.Equal(HttpStatusCode.OK, closed.StatusCode);
        await SetBranchAsync("CUBS");
        var awaiting = await StartAsync(beto);
        now = now.AddDays(10);

        var items = (await PanelAsync()).ToDictionary(i => i.Id);

        Assert.Equal(
            new Dictionary<long, (string, CurrentItem?)>
            {
                [underReview.BookletId] = ("IN_PROGRESS", new(1, 1, "UNDER_REVIEW", 10)),
                [approved.Id] = ("THIRD_SUBMISSION_APPROVED", new(3, 1, "APPROVED", 10)),
                [confirmed.Id] = ("LEVEL_CONFIRMED", new(3, 1, "APPROVED", 10)),
                [notApproved.BookletId] = ("NOT_APPROVED", new(1, 1, "UNDER_REVIEW", 10)),
                [awaiting.Id] = ("AWAITING_ADVISOR", null),
            },
            items.ToDictionary(i => i.Key, i => (i.Value.Status, i.Value.CurrentSubmission))
        );
        var item = items[approved.Id];
        Assert.Equal(approved.Leader, item.Leader);
        Assert.Equal(
            ("IM I-II", "CUBS", new GroupItem(groupId, "Tunari")),
            (item.LevelCode, item.Branch?.Code, item.ScoutGroup)
        );
        Assert.Equal((beto, Hugo), (item.Advisor?.PersonId, item.Reviewer?.PersonId));
        Assert.Equal(approved.KeyDates!.ThirdSubmission.Date, item.KeyDates?.ThirdSubmission.Date);
        Assert.Equal(Hugo, items[confirmed.Id].Reviewer?.PersonId);
        Assert.Null(items[notApproved.BookletId].Reviewer);
        Assert.Equal(ana, items[awaiting.Id].Leader.PersonId);
        Assert.Null(items[awaiting.Id].Advisor);
    }

    [Fact(DisplayName = "Escenario 2: Alerta de revisión")]
    public async Task Scenario2_ASixteenDayReviewShowsTheOverdueAlert()
    {
        var (overdue, _) = await FirstUnderReviewAsync();
        now = now.AddDays(2);
        var onTime = await OtherUnderReviewAsync();
        now = now.AddDays(14);

        var items = await PanelAsync();

        Assert.Equal(2, items.Length);
        var late = Assert.Single(items, i => i.Id == overdue.Id);
        Assert.Equal(16, late.CurrentSubmission!.DaysSinceSubmission);
        Assert.Equal(["REVIEW_OVERDUE"], late.Alerts);
        // Con 14 días todavía está en plazo.
        Assert.Empty(Assert.Single(items, i => i.Id == onTime.BookletId).Alerts);
    }

    [Fact(DisplayName = "Escenario 3: Filtro")]
    public async Task Scenario3_FilteringByRoversShowsOnlyRovers()
    {
        await EnrollAsync(Hugo);
        await OtherUnderReviewAsync();
        var rovers = new[]
        {
            await OtherUnderReviewAsync("ROVERS"),
            await OtherUnderReviewAsync("ROVERS"),
        };
        await OtherUnderReviewAsync("SCOUTS");
        Assert.Equal(4, (await PanelAsync()).Length);

        var items = await PanelAsync("?branchCode=ROVERS");

        Assert.Equal(rovers.Select(r => r.BookletId), items.Select(i => i.Id).Order());
        Assert.All(items, i => Assert.Equal("ROVERS", i.Branch?.Code));
    }

    [Fact(DisplayName = "Escenario 4: Rol no autorizado")]
    public async Task Scenario4_ALeaderWithoutASupervisionRoleIsRejected()
    {
        var (booklet, _) = await FirstUnderReviewAsync();
        foreach (var personId in new[] { ana, beto, Hugo })
        {
            Authenticate(personId);
            using var response = await client.GetAsync(Tracking);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }

        Assert.Equal(booklet.Id, Assert.Single(await PanelAsync()).Id);
    }

    private async Task<TrackedItem[]> PanelAsync(string query = "")
    {
        AsManager();
        return (await GetAsync<Panel>(Tracking + query)).Items;
    }
}
