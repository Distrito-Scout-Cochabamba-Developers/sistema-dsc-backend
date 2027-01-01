using System.Net;
using System.Net.Http.Json;
using System.Text;
using DSC.UnitTests.Application;
using Microsoft.EntityFrameworkCore;

namespace DSC.UnitTests.Api;

[Collection("Training requirements PostgreSQL")]
public class AttendanceListHttpTests(RequirementsPostgres postgres)
    : AttendanceListHttpHost(postgres)
{
    [Fact]
    public async Task Instructor_RecordsTodaysSession_AsAuthorWithPresentAndAbsent()
    {
        Authenticate(Diego);

        using var response = await RecordAsync(TodaySchedule, AllOf(true, false, true));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(ListPath(TodaySchedule), response.Headers.Location!.AbsolutePath);
        var created = (await response.Content.ReadFromJsonAsync<AttendanceList>())!;
        var read = await GetListAsync(TodaySchedule);
        Assert.Equal(created with { Attendees = [] }, read with { Attendees = [] });
        Assert.Equal(created.Attendees, read.Attendees);
        Assert.True(created.IsRecorded);
        Assert.Equal(new UserRef(Diego.UserId, Diego.PersonId, "Diego Flores"), created.RecordedBy);
        Assert.Equal(Now, created.RecordedAt);
        Assert.False(created.CanRecord);
        Assert.Equal(
            [(AnaEnrollment, true), (BetoEnrollment, false), (LuisEnrollment, true)],
            created.Attendees.Select(a => (a.EnrollmentId, a.Present!.Value)).Order()
        );
    }

    [Fact]
    public async Task WithoutToken_Gets401()
    {
        using var response = await client.GetAsync(ListPath(TodaySchedule));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task List_BeforeRecording_ShowsEveryEnrolleeWithoutPresenceSortedBySurname()
    {
        Authenticate(Diego);

        var list = await GetListAsync(TodaySchedule);

        Assert.False(list.IsRecorded);
        Assert.Null(list.RecordedBy);
        Assert.Null(list.RecordedAt);
        Assert.True(list.CanRecord);
        Assert.False(list.CanCorrect);
        Assert.Equal(
            [BetoEnrollment, LuisEnrollment, AnaEnrollment],
            list.Attendees.Select(a => a.EnrollmentId)
        );
        Assert.All(list.Attendees, a => Assert.Null(a.Present));
    }

    [Fact]
    public async Task List_IdentifiesRoverWithoutAccountByNamesAndIdCard()
    {
        Authenticate(Diego);

        var attendees = (await GetListAsync(TodaySchedule)).Attendees.ToDictionary(a =>
            a.EnrollmentId
        );

        Assert.Equal(
            new Attendee(
                LuisEnrollment,
                707,
                "Luis",
                "Choque",
                "7000001",
                "LP",
                "ROVER_WITHOUT_ACCOUNT",
                null
            ),
            attendees[LuisEnrollment]
        );
        Assert.Equal(
            new Attendee(
                AnaEnrollment,
                705,
                "Ana María",
                "Quispe Mamani",
                "9100705",
                "CB",
                "LEADER",
                null
            ),
            attendees[AnaEnrollment]
        );
        // Una condición que no se registró no se infiere.
        Assert.Equal("UNKNOWN", attendees[BetoEnrollment].AttendeeType);
    }

    [Fact]
    public async Task Instructor_OfAnotherSession_IsRejected()
    {
        Authenticate(Olga);

        using var record = await RecordAsync(TodaySchedule, AllOf(true, true, true));
        using var read = await client.GetAsync(ListPath(TodaySchedule));

        await AssertProblemAsync(
            record,
            HttpStatusCode.Forbidden,
            "urn:dsc:authorization:forbidden"
        );
        await AssertProblemAsync(read, HttpStatusCode.Forbidden, "urn:dsc:authorization:forbidden");
    }

    [Fact]
    public async Task LeaderWhoDoesNotTeach_IsRejected()
    {
        Authenticate(Ana);

        using var response = await RecordAsync(PastSchedule, AllOf(true, true, true));

        await AssertProblemAsync(
            response,
            HttpStatusCode.Forbidden,
            "urn:dsc:authorization:forbidden"
        );
    }

    [Theory]
    [MemberData(nameof(RegistrationRoles))]
    public async Task SecretariatAndAdultsCoordinator_RecordAnySessionDaysLater(int actor)
    {
        var recorder = actor == 0 ? Sara : Carla;
        Authenticate(recorder);

        using var response = await RecordAsync(PastSchedule, AllOf(false, true, false));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var list = (await response.Content.ReadFromJsonAsync<AttendanceList>())!;
        Assert.Equal(recorder.UserId, list.RecordedBy!.UserId);
        Assert.Equal(recorder == Sara, list.CanCorrect);
    }

    public static TheoryData<int> RegistrationRoles => new() { 0, 1 };

    [Theory]
    [InlineData(nameof(Diego))]
    [InlineData(nameof(Sara))]
    [InlineData(nameof(Carla))]
    public async Task CancelledSession_IsRejectedForEveryRole(string actor)
    {
        Authenticate(
            actor switch
            {
                nameof(Diego) => Diego,
                nameof(Sara) => Sara,
                _ => Carla,
            }
        );

        using var response = await RecordAsync(
            CancelledSchedule,
            Entries((CancelledAnaEnrollment, true))
        );

        await AssertProblemAsync(
            response,
            HttpStatusCode.Conflict,
            "urn:dsc:attendance:session-cancelled"
        );
        var list = await GetListAsync(CancelledSchedule);
        Assert.True(list.Cancelled);
        Assert.False(list.CanRecord);
    }

    [Fact]
    public async Task SessionBeforeItsDate_IsRejected()
    {
        Authenticate(Diego);

        using var response = await RecordAsync(FutureSchedule, AllOf(true, true, true));

        await AssertProblemAsync(
            response,
            HttpStatusCode.Conflict,
            "urn:dsc:attendance:session-not-started"
        );
        Assert.False((await GetListAsync(FutureSchedule)).CanRecord);
    }

    [Fact]
    public async Task AlreadyRecordedList_IsRejectedAndKeepsTheFirstRecording()
    {
        Authenticate(Diego);
        using var first = await RecordAsync(TodaySchedule, AllOf(true, true, true));

        using var second = await RecordAsync(TodaySchedule, AllOf(false, false, false));

        await AssertProblemAsync(
            second,
            HttpStatusCode.Conflict,
            "urn:dsc:attendance:already-recorded"
        );
        Assert.All((await GetListAsync(TodaySchedule)).Attendees, a => Assert.True(a.Present));
    }

    [Fact]
    public async Task ConcurrentRecordings_KeepASingleList()
    {
        Authenticate(Diego);

        var responses = await Task.WhenAll(
            Enumerable.Range(0, 4).Select(_ => RecordAsync(TodaySchedule, AllOf(true, false, true)))
        );

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        foreach (var response in responses.Where(r => r.StatusCode != HttpStatusCode.Created))
            await AssertProblemAsync(
                response,
                HttpStatusCode.Conflict,
                "urn:dsc:attendance:already-recorded"
            );
    }

    public static TheoryData<string> InvalidEntries =>
        new()
        {
            """{"entries":[{"enrollmentId":941,"present":true},{"enrollmentId":942,"present":true}]}""",
            """{"entries":[{"enrollmentId":941,"present":true},{"enrollmentId":942,"present":true},{"enrollmentId":943,"present":true},{"enrollmentId":951,"present":true}]}""",
            """{"entries":[{"enrollmentId":941,"present":true},{"enrollmentId":942,"present":true},{"enrollmentId":943,"present":true},{"enrollmentId":943,"present":false}]}""",
            """{"entries":[{"enrollmentId":941,"present":true},{"enrollmentId":942,"present":true},{"enrollmentId":943}]}""",
            """{"entries":[{"enrollmentId":941,"present":true},{"enrollmentId":942,"present":true},null]}""",
            """{}""",
        };

    [Theory]
    [MemberData(nameof(InvalidEntries))]
    public async Task EntriesThatDoNotCoverExactlyTheEnrollees_AreRejected(string json)
    {
        Authenticate(Diego);

        using var response = await client.PostAsync(
            ListPath(TodaySchedule),
            new StringContent(json, Encoding.UTF8, "application/json")
        );

        await AssertProblemAsync(
            response,
            HttpStatusCode.BadRequest,
            "urn:dsc:attendance:invalid-entries"
        );
        Assert.False((await GetListAsync(TodaySchedule)).IsRecorded);
    }

    [Fact]
    public async Task UnknownSession_Gets404()
    {
        Authenticate(Sara);

        using var read = await client.GetAsync(ListPath(999_999));
        using var record = await RecordAsync(999_999, AllOf(true, true, true));

        Assert.Equal(HttpStatusCode.NotFound, read.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, record.StatusCode);
    }

    [Theory]
    [InlineData("GET", "modules", false)]
    [InlineData("GET", "modules", true)]
    [InlineData("GET", "modules/900", false)]
    [InlineData("GET", "modules/900", true)]
    [InlineData("GET", "lookup-ci/9100705", false)]
    [InlineData("GET", "lookup-ci/9100705", true)]
    [InlineData("POST", "register", false)]
    [InlineData("POST", "register", true)]
    public async Task SelfRegistrationRoutes_NoLongerExist(
        string method,
        string route,
        bool authenticated
    )
    {
        if (authenticated)
            Authenticate(Sara);
        using var request = new HttpRequestMessage(new(method), $"/api/attendance/{route}");
        if (method == "POST")
            request.Content = JsonContent.Create(new { });

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        // Un 404 de un controlador trae ProblemDetails; sin ruta, el cuerpo llega vacío.
        Assert.Empty(await response.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task MySessions_AreTheOnesITeachWithTheirRecordingState()
    {
        Authenticate(Diego);
        using var _ = await RecordAsync(TodaySchedule, AllOf(true, true, true));

        var sessions = (await client.GetFromJsonAsync<SessionItem[]>(SessionsPath))!;

        Assert.Equal(
            [
                new SessionItem(
                    TodaySchedule,
                    Programming,
                    "Módulo 3 - Programa de jóvenes",
                    2,
                    "2026-12-03",
                    "09:00",
                    "12:00",
                    false,
                    true,
                    false,
                    null
                ),
                new SessionItem(
                    CancelledSchedule,
                    910,
                    "Módulo 3 - Programa de jóvenes",
                    1,
                    "2026-12-03",
                    "14:00",
                    "17:00",
                    true,
                    false,
                    false,
                    "CANCELLED"
                ),
                new SessionItem(
                    FutureSchedule,
                    Programming,
                    "Módulo 3 - Programa de jóvenes",
                    3,
                    "2026-12-10",
                    "09:00",
                    "12:00",
                    false,
                    false,
                    false,
                    "NOT_STARTED"
                ),
            ],
            sessions
        );
    }

    [Fact]
    public async Task AllSessions_FilteredByDate_ForTheSecretariat()
    {
        Authenticate(Sara);

        var sessions = (
            await client.GetFromJsonAsync<SessionItem[]>(
                $"{SessionsPath}?scope=all&from=2026-11-01&to=2026-12-03"
            )
        )!;

        Assert.Equal(
            [PastSchedule, TodaySchedule, CancelledSchedule],
            sessions.Select(s => s.ScheduleId)
        );
        Assert.Equal([true, true, false], sessions.Select(s => s.CanRecord));
    }

    [Fact]
    public async Task AllSessions_ForAnInstructor_Gets403()
    {
        Authenticate(Diego);

        using var response = await client.GetAsync($"{SessionsPath}?scope=all");

        await AssertProblemAsync(
            response,
            HttpStatusCode.Forbidden,
            "urn:dsc:authorization:forbidden"
        );
    }
}
