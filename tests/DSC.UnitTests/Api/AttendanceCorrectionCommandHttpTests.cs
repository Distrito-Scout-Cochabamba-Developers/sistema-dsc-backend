using System.Net;
using System.Net.Http.Json;
using System.Text;
using DSC.UnitTests.Application;
using Microsoft.EntityFrameworkCore;

namespace DSC.UnitTests.Api;

[Collection("Training requirements PostgreSQL 2")]
public class AttendanceCorrectionCommandHttpTests(RequirementsPostgres postgres)
    : AttendanceListHttpHost(postgres)
{
    private Task<HttpResponseMessage> Correct(string json) =>
        client.PostAsync(
            $"{ListPath(TodaySchedule)}/corrections",
            new StringContent(json, Encoding.UTF8, "application/json")
        );

    [Fact]
    public async Task MultipleChangesIgnoreUnchangedAndRevokeApproval()
    {
        Authenticate(Sara);
        await db.Database.ExecuteSqlRawAsync(
            "UPDATE training_module_schedule SET session_date = '2026-12-02' WHERE id = 903"
        );
        using var first = await RecordAsync(PastSchedule, AllOf(true, true, true));
        using var second = await RecordAsync(TodaySchedule, AllOf(true, false, true));
        using var last = await RecordAsync(FutureSchedule, AllOf(true, true, true));
        using var response = await Correct(
            "{\"entries\":[{\"enrollmentId\":941,\"present\":false},{\"enrollmentId\":942,\"present\":true},{\"enrollmentId\":943,\"present\":true}]}"
        );
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var changes = await db.AttendanceCorrections.AsNoTracking().ToListAsync();
        Assert.Equal(2, changes.Count);
        Assert.All(changes, x => Assert.Null(x.Reason));
        var approvals = await db
            .ModuleApprovals.AsNoTracking()
            .ToDictionaryAsync(x => x.TrainingModuleEnrollmentId);
        Assert.False(approvals[AnaEnrollment].Approved);
        Assert.True(approvals[BetoEnrollment].Approved);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task NonSecretariatCannotCorrect(int actor)
    {
        Authenticate(actor == 0 ? Diego : Carla);
        using var response = await Correct("{\"entries\":[]}");
        await AssertProblemAsync(
            response,
            HttpStatusCode.Forbidden,
            "urn:dsc:authorization:forbidden"
        );
    }

    [Fact]
    public async Task UnrecordedAndMissingSessionReturnExpectedErrors()
    {
        Authenticate(Sara);
        using var unrecorded = await Correct("{\"entries\":[]}");
        await AssertProblemAsync(
            unrecorded,
            HttpStatusCode.Conflict,
            "urn:dsc:attendance:not-recorded"
        );
        using var missing = await client.PostAsJsonAsync(
            $"{ListPath(99999)}/corrections",
            new { entries = Array.Empty<object>() }
        );
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"entries\":[null]}")]
    [InlineData("{\"entries\":[{\"enrollmentId\":941}]}")]
    [InlineData("{\"entries\":[{\"enrollmentId\":951,\"present\":true}]}")]
    [InlineData(
        "{\"entries\":[{\"enrollmentId\":941,\"present\":true},{\"enrollmentId\":941,\"present\":false}]}"
    )]
    public async Task InvalidEntriesAreRejected(string json)
    {
        Authenticate(Sara);
        using var recorded = await RecordAsync(TodaySchedule, AllOf(false, true, true));
        using var response = await Correct(json);
        await AssertProblemAsync(
            response,
            HttpStatusCode.BadRequest,
            "urn:dsc:attendance:invalid-entries"
        );
        Assert.Empty(await db.AttendanceCorrections.AsNoTracking().ToListAsync());
    }

    [Fact]
    public async Task LongReasonAndUnchangedEntriesAreRejected()
    {
        Authenticate(Sara);
        using var recorded = await RecordAsync(TodaySchedule, AllOf(false, true, true));
        using var longReason = await client.PostAsJsonAsync(
            $"{ListPath(TodaySchedule)}/corrections",
            new
            {
                entries = new[] { new { enrollmentId = AnaEnrollment, present = true } },
                reason = new string('x', 256),
            }
        );
        await AssertProblemAsync(
            longReason,
            HttpStatusCode.BadRequest,
            "urn:dsc:attendance:invalid-entries"
        );
        using var unchanged = await Correct(
            "{\"entries\":[{\"enrollmentId\":941,\"present\":false}]}"
        );
        await AssertProblemAsync(
            unchanged,
            HttpStatusCode.BadRequest,
            "urn:dsc:attendance:no-changes"
        );
    }

    [Fact]
    public async Task ConcurrentIdenticalCorrectionsProduceOneAudit()
    {
        Authenticate(Sara);
        using var recorded = await RecordAsync(TodaySchedule, AllOf(false, true, true));
        var responses = await Task.WhenAll(
            Enumerable
                .Range(0, 4)
                .Select(_ => Correct("{\"entries\":[{\"enrollmentId\":941,\"present\":true}]}"))
        );
        Assert.Single(responses, x => x.StatusCode == HttpStatusCode.OK);
        foreach (var response in responses.Where(x => x.StatusCode != HttpStatusCode.OK))
            await AssertProblemAsync(
                response,
                HttpStatusCode.BadRequest,
                "urn:dsc:attendance:no-changes"
            );
        Assert.Single(await db.AttendanceCorrections.AsNoTracking().ToListAsync());
    }

    [Fact]
    public async Task FailedRecalculationRollsBackCorrectionAndAudit()
    {
        Authenticate(Sara);
        await db.Database.ExecuteSqlRawAsync(
            "UPDATE training_module_schedule SET session_date = '2026-12-02' WHERE id = 903"
        );
        using var first = await RecordAsync(PastSchedule, AllOf(true, true, true));
        using var second = await RecordAsync(TodaySchedule, AllOf(false, true, true));
        using var last = await RecordAsync(FutureSchedule, AllOf(true, true, true));
        await db.Database.ExecuteSqlRawAsync(
            "CREATE FUNCTION reject_approval() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'rejected'; END $$; CREATE TRIGGER reject_approval BEFORE UPDATE ON module_approval FOR EACH ROW EXECUTE FUNCTION reject_approval();"
        );
        using var response = await Correct(
            "{\"entries\":[{\"enrollmentId\":941,\"present\":true}]}"
        );
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.False(
            (await GetListAsync(TodaySchedule))
                .Attendees.Single(x => x.EnrollmentId == AnaEnrollment)
                .Present
        );
        Assert.Empty(await db.AttendanceCorrections.AsNoTracking().ToListAsync());
    }

    [Fact]
    public async Task SecretaryCorrectsAbsence_RecordsAuditAndApprovesModule()
    {
        Authenticate(Sara);
        await db.Database.ExecuteSqlRawAsync(
            "UPDATE training_module_schedule SET session_date = '2026-12-02' WHERE id = 903"
        );
        using var first = await RecordAsync(PastSchedule, AllOf(true, true, true));
        using var second = await RecordAsync(TodaySchedule, AllOf(false, true, true));
        using var last = await RecordAsync(FutureSchedule, AllOf(true, true, true));
        Assert.Equal(HttpStatusCode.Created, last.StatusCode);

        using var response = await client.PostAsJsonAsync(
            $"{ListPath(TodaySchedule)}/corrections",
            new
            {
                entries = new[] { new { enrollmentId = AnaEnrollment, present = true } },
                reason = "Planilla",
            }
        );

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var list = (await response.Content.ReadFromJsonAsync<AttendanceList>())!;
        Assert.True(list.Attendees.Single(x => x.EnrollmentId == AnaEnrollment).Present);
        var audit = await db.AttendanceCorrections.AsNoTracking().SingleAsync();
        Assert.False(audit.PreviousPresent);
        Assert.True(audit.NewPresent);
        Assert.Equal(Sara.UserId, audit.CorrectedByUserId);
        Assert.Equal(Now.UtcDateTime, audit.CorrectedAt);
        Assert.Equal("Planilla", audit.Reason);
        var approval = await db
            .ModuleApprovals.AsNoTracking()
            .SingleAsync(x => x.TrainingModuleEnrollmentId == AnaEnrollment);
        Assert.True(approval.Approved);
    }
}
