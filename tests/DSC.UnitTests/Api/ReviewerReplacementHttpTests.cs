using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using DSC.Infrastructure.Persistence;
using DSC.UnitTests.Application;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace DSC.UnitTests.Api;

/// <summary>Cada causa que sustituye al revisor confirma todos sus efectos o ninguno.</summary>
[Collection("Training requirements PostgreSQL 6")]
public class ReviewerReplacementHttpTests(RequirementsPostgres postgres)
    : ReviewAssignmentHttpHost(postgres)
{
    private const long Manager = 961;
    private readonly CommandCounter commands = new();

    private sealed class CommandCounter : DbCommandInterceptor
    {
        private int count;

        public int Reset() => Interlocked.Exchange(ref count, 0);

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default
        )
        {
            Interlocked.Increment(ref count);
            return ValueTask.FromResult(result);
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        )
        {
            Interlocked.Increment(ref count);
            return ValueTask.FromResult(result);
        }
    }

    protected override void Configure(WebApplicationBuilder builder)
    {
        base.Configure(builder);
        builder.Services.ConfigureDbContext<ScoutDbContext>(options =>
            options.AddInterceptors(commands)
        );
    }

    [Theory]
    [InlineData("reject", "REJECTED")]
    [InlineData("remove", "REPLACED")]
    [InlineData("advise", "REPLACED")]
    [InlineData("choose", "REPLACED")]
    public async Task AFailureAfterClosingTheOutgoingAssignmentUndoesTheWholeOperation(
        string cause,
        string outgoingStatus
    )
    {
        var membershipId = await MemberAsync(Carla);
        var booklet = await SubmittedBookletAsync();
        await MemberAsync(Hugo);
        var assignmentId = Assert.Single(await AssignmentsAsync(Carla)).Id;
        long advisoryId = 0;
        if (cause == "advise")
        {
            await ActAsync(ana, booklet.Advisory!.Id, "terminate");
            advisoryId = (await RequestAsync(booklet.Id, Carla)).Id;
        }
        await FailOnInsertAsync(
            "review_assignment",
            $"""
            EXISTS (SELECT 1 FROM review_assignment a JOIN review_assignment_change c ON c.assignment_id = a.id
                WHERE a.id = {assignmentId} AND a.status = '{outgoingStatus}' AND c.status = a.status)
            """
        );
        var before = await SnapshotAsync();

        using var response = await SendAsync();

        await AssertProblemAsync(response, HttpStatusCode.InternalServerError, null);
        Assert.Equal(before, await SnapshotAsync());
        Assert.Equal(Carla, await ReviewerOfAsync(booklet.Id));

        Task<HttpResponseMessage> SendAsync()
        {
            Authenticate(Carla);
            switch (cause)
            {
                case "reject":
                    return client.PostAsync($"{Assignments}/{assignmentId}/reject", null);
                case "advise":
                    return PostAsync(advisoryId, "accept");
                case "remove":
                    return RemoveAsync(membershipId, "Cambio de distrito");
                case "choose":
                    Authenticate(Eva, TrainingManager);
                    return client.PostAsJsonAsync(
                        $"{Booklets}/{booklet.Id}/reviewer",
                        new
                        {
                            reviewerPersonId = Hugo,
                            expectedAssignmentId = assignmentId,
                            reason = "Cambio de disponibilidad",
                        }
                    );
                default:
                    throw new ArgumentOutOfRangeException(nameof(cause), cause, null);
            }
        }
    }

    [Fact]
    public async Task AFailureInTheSecondBookletAlsoUndoesTheRemovalAndTheFirstReplacement()
    {
        var membershipId = await MemberAsync(Hugo);
        await MemberAsync(Iris);
        var ids = await LoadAsync(Hugo, 2);
        await FailOnInsertAsync(
            "review_assignment",
            $"""
            NEW.booklet_id = {ids[1]}
            AND EXISTS (SELECT 1 FROM review_assignment
                WHERE booklet_id = {ids[0]} AND reviewer_person_id = {Iris} AND status = 'PENDING')
            AND EXISTS (SELECT 1 FROM notification WHERE recipient_person_id = {Iris})
            AND EXISTS (SELECT 1 FROM review_assignment
                WHERE booklet_id = {ids[1]} AND reviewer_person_id = {Hugo} AND status = 'REPLACED')
            """
        );
        var before = await SnapshotAsync();

        using var response = await RemoveAsync(membershipId);

        await AssertProblemAsync(response, HttpStatusCode.InternalServerError, null);
        Assert.Equal(before, await SnapshotAsync());
        Assert.All(await AssignmentsAsync(Hugo), a => Assert.Equal("ACCEPTED", a.Status));
        Assert.Empty(await NotificationsAsync(Iris));
    }

    [Fact]
    public async Task WithoutCandidatesTheRemovalStandsAndEachBookletAlertsEachManagerOnce()
    {
        await RoleHolderAsync(Manager, TrainingManager);
        await RoleHolderAsync(Manager + 1, TrainingManager);
        var membershipId = await MemberAsync(Hugo);
        var ids = await LoadAsync(Hugo, 2);

        using var response = await RemoveAsync(membershipId);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        foreach (var id in ids)
            Assert.Null(await ReviewerOfAsync(id));
        Assert.All(await AssignmentsAsync(Hugo), a => Assert.Equal("REPLACED", a.Status));
        foreach (var manager in new[] { Manager, Manager + 1 })
            Assert.Equal(
                ids.Select(id => $"/formacion/cuadernillo/{id}/envios"),
                (await NotificationsAsync(manager, "NO_REVIEWER_AVAILABLE"))
                    .Select(n => n.Link)
                    .Order()
            );
    }

    [Fact]
    public async Task AFailureWhileAlertingThatNobodyIsAvailableUndoesTheRemoval()
    {
        await RoleHolderAsync(Manager, TrainingManager);
        var membershipId = await MemberAsync(Hugo);
        var ids = await LoadAsync(Hugo, 2);
        await FailOnInsertAsync(
            "notification",
            $"""
            NEW.link LIKE '%/{ids[1]}/%'
            AND EXISTS (SELECT 1 FROM notification WHERE recipient_person_id = {Manager})
            """
        );
        var before = await SnapshotAsync();

        using var response = await RemoveAsync(membershipId);

        await AssertProblemAsync(response, HttpStatusCode.InternalServerError, null);
        Assert.Equal(before, await SnapshotAsync());
    }

    [Fact]
    public async Task AReviewerWhoLosesTheAdvisorRequirementsKeepsTheReview()
    {
        await MemberAsync(Carla);
        var booklet = await SubmittedBookletAsync();
        await MemberAsync(Hugo);
        await ActAsync(ana, booklet.Advisory!.Id, "terminate");
        var advisory = await RequestAsync(booklet.Id, Carla);
        await db.Database.ExecuteSqlAsync(
            $"""
            UPDATE scout_leader_training_level
            SET withdrawn_at = now(), withdrawn_by_user_id = {GrantingUser}, withdrawal_reason = 'Dato de prueba'
            WHERE person_id = {Carla}
            """
        );

        Authenticate(Carla);
        using var response = await PostAsync(advisory.Id, "accept");

        await AssertProblemAsync(response, HttpStatusCode.Conflict, "urn:dsc:advisory:cancelled");
        await using var other = OpenDb();
        Assert.Equal(
            "CANCELLED",
            await other
                .Database.SqlQuery<string>(
                    $"SELECT status AS \"Value\" FROM advisory WHERE id = {advisory.Id}"
                )
                .SingleAsync()
        );
        Assert.Equal(Carla, await ReviewerOfAsync(booklet.Id));
        Assert.Empty(await AssignmentsAsync(Hugo));
    }

    [Fact]
    public async Task TheCommandsOfARemovalGrowLinearlyWithItsBooklets()
    {
        await MemberAsync(Juan);
        var membershipId = await MemberAsync(Hugo);
        var two = await CommandsOfRemovingWithAsync(2);
        var three = await CommandsOfRemovingWithAsync(3);
        var four = await CommandsOfRemovingWithAsync(4);
        var five = await CommandsOfRemovingWithAsync(5);

        Assert.Equal(2 + 3 + 4 + 5, (await AssignmentsAsync(Juan)).Length);
        Assert.Equal(three - two, five - four);

        async Task<int> CommandsOfRemovingWithAsync(int count)
        {
            await LoadAsync(Hugo, count);
            var used = await CommandsOfRemovingAsync(membershipId);
            membershipId = await JoinCommissionAsync(Hugo);
            return used;
        }
    }

    private async Task<int> CommandsOfRemovingAsync(long membershipId)
    {
        commands.Reset();
        using var response = await RemoveAsync(membershipId);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return commands.Reset();
    }

    /// <summary>Hace fallar el alta en la tabla solo cuando ya se escribió lo que exige la condición.</summary>
    private Task FailOnInsertAsync(string table, string condition) =>
        db.Database.ExecuteSqlRawAsync(
            $"""
            CREATE FUNCTION fail_insert() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                IF {condition} THEN RAISE EXCEPTION 'Fallo de prueba'; END IF;
                RETURN NEW;
            END $$;
            CREATE TRIGGER fail_insert BEFORE INSERT ON {table}
                FOR EACH ROW EXECUTE FUNCTION fail_insert();
            """
        );

    /// <summary>Filas que una sustitución puede tocar, leídas desde otra conexión.</summary>
    private async Task<string[]> SnapshotAsync()
    {
        await using var other = OpenDb();
        return
        [
            .. await other
                .Database.SqlQuery<string>(
                    $"""
                    SELECT 'booklet' || t::text AS "Value" FROM booklet t
                    UNION ALL SELECT 'assignment' || t::text FROM review_assignment t
                    UNION ALL SELECT 'assignment change' || t::text FROM review_assignment_change t
                    UNION ALL SELECT 'membership' || t::text FROM review_commission_membership t
                    UNION ALL SELECT 'membership change' || t::text FROM review_commission_membership_change t
                    UNION ALL SELECT 'advisory' || t::text FROM advisory t
                    UNION ALL SELECT 'advisory change' || t::text FROM advisory_change t
                    UNION ALL SELECT 'notification' || t::text FROM notification t
                    ORDER BY 1
                    """
                )
                .ToListAsync(),
        ];
    }
}
