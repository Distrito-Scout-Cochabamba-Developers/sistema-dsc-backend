using System.Net;
using System.Net.Http.Json;
using DSC.UnitTests.Application;
using Microsoft.EntityFrameworkCore;

namespace DSC.UnitTests.Api;

/// <summary>Historia 5.4 (#71): el revisor termina la revisión de un envío con observaciones por archivo.</summary>
[Collection("Training requirements PostgreSQL 2")]
public class SubmissionReviewHttpTests(RequirementsPostgres postgres)
    : ReviewAssignmentHttpHost(postgres)
{
    private const string AlreadyReviewed = "urn:dsc:submission:already-reviewed";
    private const string InvalidObservation = "urn:dsc:submission:invalid-observation";
    private const string Forbidden = "urn:dsc:authorization:forbidden";

    [Fact]
    public async Task Scenario1_TheFirstSubmissionOnlyEndsObservedAndEnablesTheSecond()
    {
        var (booklet, first) = await UnderReviewByHugoAsync();
        Authenticate(Hugo);
        using (var approved = await ReviewAsync(first.Id, "APPROVED"))
            await AssertProblemAsync(
                approved,
                HttpStatusCode.BadRequest,
                "urn:dsc:submission:first-cannot-be-approved"
            );
        Assert.Null((await BookletAsync(booklet.Id)).NextSubmission);
        Assert.Empty(await NotificationsAsync(ana, "REVIEW_FINISHED"));

        now = now.AddDays(3);
        var reviewed = await ReviewedAsync(first, text: "  Falta la evaluación.  ");

        Assert.Equal("OBSERVED", reviewed.Status);
        Assert.Equal(
            new ReviewItem("OBSERVED", new(Hugo, "Hugo Ficticia"), now.UtcDateTime),
            reviewed.Review
        );
        Assert.Equal(
            [null, "Falta la evaluación."],
            reviewed.Files.Select(f => f.Observation).ToArray()
        );
        Assert.Equal(new(2, 1, true), (await BookletAsync(booklet.Id)).NextSubmission);
        Assert.Null(Assert.Single(await AssignmentsAsync(Hugo)).PendingSubmissionId);
        foreach (var personId in new[] { ana, beto })
        {
            var finished = Assert.Single(await NotificationsAsync(personId, "REVIEW_FINISHED"));
            Assert.Equal(
                $"/formacion/cuadernillo/{booklet.Id}/envios?envio={first.Id}",
                finished.Link
            );
        }
        Assert.Contains(
            "envío de tu cuadernillo IM I-II",
            Assert.Single(await NotificationsAsync(ana, "REVIEW_FINISHED")).Text
        );
        Assert.Contains(
            "envío del cuadernillo IM I-II de Ana Ficticia",
            Assert.Single(await NotificationsAsync(beto, "REVIEW_FINISHED")).Text
        );
    }

    [Fact]
    public async Task Scenario2_ApprovingTheSecondSubmissionEnablesTheThird()
    {
        var (booklet, first) = await UnderReviewByHugoAsync();
        await ReviewedAsync(first);
        var second = await SubmittedAsync(booklet.Id, number: 2);

        Authenticate(Hugo);
        using var response = await ReviewAsync(
            second.Id,
            "APPROVED",
            (ExcelOf(second), "Buen ciclo; cuida la ortografía.")
        );

        var approved = await ReadAsync<SubmissionItem>(response, HttpStatusCode.OK);
        Assert.Equal(("APPROVED", "APPROVED"), (approved.Status, approved.Review!.Result));
        Assert.Equal(
            "Buen ciclo; cuida la ortografía.",
            approved.Files.Single(f => f.Observation is not null).Observation
        );
        var after = await BookletAsync(booklet.Id);
        Assert.Equal(("IN_PROGRESS", new(3, 1, false)), (after.Status, after.NextSubmission));
        Assert.Equal(2, (await NotificationsAsync(ana, "REVIEW_FINISHED")).Length);
        Assert.Equal(2, (await NotificationsAsync(beto, "REVIEW_FINISHED")).Length);
    }

    [Fact]
    public async Task Scenario3_ObservedNeedsAValidObservationOfAFileOfThatVersion()
    {
        var (booklet, first) = await UnderReviewByHugoAsync();
        await ReviewedAsync(first);
        var second = await SubmittedAsync(booklet.Id, number: 2);
        var excel = ExcelOf(second);
        Authenticate(Hugo);

        await AssertInvalidAsync("urn:dsc:submission:observation-required");
        await AssertInvalidAsync(InvalidObservation, (excel, "   "));
        await AssertInvalidAsync(InvalidObservation, (excel, null));
        await AssertInvalidAsync(InvalidObservation, (excel, new string('a', 4001)));
        await AssertInvalidAsync(InvalidObservation, (excel, "Una"), (excel, "Otra"));
        await AssertInvalidAsync(InvalidObservation, (excel, "Bien"), (ExcelOf(first), "Ajeno"));
        await AssertInvalidAsync(InvalidObservation, (99999, "No existe"));
        foreach (var result in new[] { null, "", "UNDER_REVIEW", "observed" })
        {
            using var unknown = await ReviewAsync(second.Id, result, (excel, "Texto"));
            await AssertProblemAsync(unknown, HttpStatusCode.BadRequest, null);
        }
        foreach (
            var body in new object[]
            {
                new { result = "OBSERVED" },
                new { result = "OBSERVED", observations = new object?[] { null } },
            }
        )
        {
            using var incomplete = await client.PostAsJsonAsync(
                $"/api/v1/submissions/{second.Id}/review",
                body
            );
            Assert.Equal(HttpStatusCode.BadRequest, incomplete.StatusCode);
        }

        var unchanged = (await SubmissionsAsync(booklet.Id))[1];
        Assert.Equal(("UNDER_REVIEW", null), (unchanged.Status, unchanged.Review));
        Assert.Single(await NotificationsAsync(ana, "REVIEW_FINISHED"));

        async Task AssertInvalidAsync(string type, params (long, string?)[] observations)
        {
            using var response = await ReviewAsync(second.Id, "OBSERVED", observations);
            await AssertProblemAsync(response, HttpStatusCode.BadRequest, type);
        }
    }

    [Fact]
    public async Task Scenario4_OnlyTheCurrentReviewerWhoAcceptedReviewsAndOnlyOnce()
    {
        await MemberAsync(Hugo);
        await MemberAsync(Iris, "SCOUTS");
        var booklet = await AdvisedBookletAsync();
        var first = await SubmittedAsync(booklet.Id);
        var observation = (ExcelOf(first), "Texto");
        Authenticate(Hugo);
        using (var pending = await ReviewAsync(first.Id, "OBSERVED", observation))
            await AssertProblemAsync(
                pending,
                HttpStatusCode.Conflict,
                "urn:dsc:review-assignment:not-accepted"
            );
        using (var missing = await ReviewAsync(99999, "OBSERVED", observation))
            await AssertProblemAsync(
                missing,
                HttpStatusCode.NotFound,
                "urn:dsc:submission:not-found"
            );
        await AnswerAsync(Hugo, "accept");

        foreach (
            var (person, role) in new[]
            {
                (Iris, "SCOUT_LEADER"),
                (ana, "SCOUT_LEADER"),
                (beto, "SCOUT_LEADER"),
                (Eva, TrainingManager),
            }
        )
        {
            Authenticate(person, role);
            using var forbidden = await ReviewAsync(first.Id, "OBSERVED", observation);
            await AssertProblemAsync(forbidden, HttpStatusCode.Forbidden, Forbidden);
        }

        await ReviewedAsync(first);
        using var again = await ReviewAsync(first.Id, "OBSERVED", observation);
        await AssertProblemAsync(again, HttpStatusCode.Conflict, AlreadyReviewed);
    }

    [Fact]
    public async Task Scenario6_EveryVersionShowsItsObservationsToWhoeverReadsTheBooklet()
    {
        var (booklet, first) = await UnderReviewByHugoAsync();
        await ReviewedAsync(first, text: "Primera");
        await ReviewedAsync(await SubmittedAsync(booklet.Id, number: 2), text: "Segunda");
        await SubmittedAsync(booklet.Id, number: 2, version: 2);

        foreach (
            var (person, role) in new[]
            {
                (ana, "SCOUT_LEADER"),
                (beto, "SCOUT_LEADER"),
                (Hugo, "SCOUT_LEADER"),
                (Eva, TrainingManager),
                (Eva, AdultsCoordinator),
            }
        )
        {
            var all = await SubmissionsAsync(booklet.Id, person, role);
            Assert.Equal(
                [(1, 1, "OBSERVED"), (2, 1, "OBSERVED"), (2, 2, "UNDER_REVIEW")],
                all.Select(s => (s.Number, s.Version, s.Status))
            );
            Assert.Equal(
                ["Primera", "Segunda", null],
                all.Select(s => s.Files.Single(f => f.Kind == "PROGRAM_CYCLE").Observation)
            );
            Assert.All(all, s => Assert.Null(s.Files.Single(f => f.Kind == "BOOKLET").Observation));
            Assert.Equal([Hugo, Hugo, null], all.Select(s => s.Review?.Reviewer.PersonId));
        }

        Authenticate(Carla);
        using var forbidden = await client.GetAsync($"{Booklets}/{booklet.Id}/submissions");
        await AssertProblemAsync(forbidden, HttpStatusCode.Forbidden, Forbidden);
        using var unknown = await client.GetAsync($"{Booklets}/99999/submissions");
        await AssertProblemAsync(unknown, HttpStatusCode.NotFound, "urn:dsc:booklet:not-found");
    }

    [Fact]
    public async Task ApprovingTheThirdSubmissionLeavesTheBookletReadyToConfirmEvenWithoutAdvisor()
    {
        var (booklet, first) = await UnderReviewByHugoAsync();
        await ReviewedAsync(first);
        await ReviewedAsync(await SubmittedAsync(booklet.Id, number: 2), "APPROVED");
        // El tercer envío todavía no tiene endpoint (historia 6.1).
        await db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO submission (booklet_id, number, version, status, submitted_at, submitted_by_person_id)
                VALUES ({booklet.Id}, 3, 1, 'UNDER_REVIEW', now(), {beto})
            """
        );
        var third = (await SubmissionsAsync(booklet.Id)).Single(s => s.Number == 3);
        await ActAsync(ana, booklet.Advisory!.Id, "terminate");

        await ReviewedAsync(third, "APPROVED");

        Assert.Equal("THIRD_SUBMISSION_APPROVED", (await BookletAsync(booklet.Id)).Status);
        Assert.Equal(3, (await NotificationsAsync(ana, "REVIEW_FINISHED")).Length);
        // Beto ya no es su asesor.
        Assert.Equal(2, (await NotificationsAsync(beto, "REVIEW_FINISHED")).Length);
    }

    [Fact]
    public async Task AClosedBookletIsNotReviewed()
    {
        var (booklet, first) = await UnderReviewByHugoAsync();
        await SetBookletStatusAsync(booklet.Id, "NOT_APPROVED");
        Authenticate(Hugo);

        using var response = await ReviewAsync(first.Id, "OBSERVED", (ExcelOf(first), "Texto"));

        await AssertProblemAsync(response, HttpStatusCode.Conflict, "urn:dsc:booklet:closed");
    }

    [Fact]
    public async Task OfTwoSimultaneousReviewsOnlyOneIsKept()
    {
        var (booklet, first) = await UnderReviewByHugoAsync();
        var excel = ExcelOf(first);
        Authenticate(Hugo);

        var responses = await CompeteForBookletAsync(
            booklet.Id,
            () => ReviewAsync(first.Id, "OBSERVED", (excel, "Primera")),
            () => ReviewAsync(first.Id, "OBSERVED", (excel, "Segunda"))
        );

        Assert.Equal(HttpStatusCode.OK, responses[0].StatusCode);
        await AssertProblemAsync(responses[1], HttpStatusCode.Conflict, AlreadyReviewed);
        var kept = Assert.Single(await SubmissionsAsync(booklet.Id));
        Assert.Equal("Primera", kept.Files.Single(f => f.Id == excel).Observation);
        Assert.Single(await NotificationsAsync(ana, "REVIEW_FINISHED"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AReviewAndTheRemovalOfItsReviewerApplyInOrder(bool reviewFirst)
    {
        var membershipId = await MemberAsync(Hugo);
        await MemberAsync(Iris, "SCOUTS");
        var booklet = await AdvisedBookletAsync();
        var first = await SubmittedAsync(booklet.Id);
        await AnswerAsync(Hugo, "accept");
        Func<Task<HttpResponseMessage>> review = () =>
        {
            Authenticate(Hugo);
            return ReviewAsync(first.Id, "OBSERVED", (ExcelOf(first), "Texto"));
        };
        Func<Task<HttpResponseMessage>> remove = () => RemoveAsync(membershipId);

        var responses = await CompeteForBookletAsync(
            booklet.Id,
            reviewFirst ? [review, remove] : [remove, review]
        );

        Assert.Equal(HttpStatusCode.OK, responses[0].StatusCode);
        Assert.Equal(Iris, await ReviewerOfAsync(booklet.Id));
        var submission = Assert.Single(await SubmissionsAsync(booklet.Id));
        if (reviewFirst)
        {
            Assert.Equal(HttpStatusCode.OK, responses[1].StatusCode);
            // Quien revisó conserva su nombre aunque ya no sea miembro.
            Assert.Equal(new PersonItem(Hugo, "Hugo Ficticia"), submission.Review!.Reviewer);
        }
        else
        {
            await AssertProblemAsync(responses[1], HttpStatusCode.Forbidden, Forbidden);
            Assert.Equal(("UNDER_REVIEW", null), (submission.Status, submission.Review));
        }
    }

    private Task<SubmissionItem[]> SubmissionsAsync(long bookletId) =>
        SubmissionsAsync(bookletId, ana, "SCOUT_LEADER");

    private Task<SubmissionItem[]> SubmissionsAsync(long bookletId, long personId, string role)
    {
        Authenticate(personId, role);
        return GetAsync<SubmissionItem[]>($"{Booklets}/{bookletId}/submissions");
    }
}
