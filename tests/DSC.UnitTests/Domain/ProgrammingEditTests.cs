using DSC.Domain.Entities;
using DSC.Domain.Enums;
using DSC.Domain.Exceptions;
using Instructor = DSC.Domain.Entities.TrainingModuleSession.InstructorAssignmentSpec;

namespace DSC.UnitTests.Domain;

/// <summary>Dos sesiones: la 11 ya pasó y la 12 sigue pendiente. Dicta 90; están inscritos 1, 2 y 3.</summary>
public class ProgrammingEditTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 16, 0, 0, TimeSpan.Zero);
    private static readonly Dictionary<long, Facility> NoFacilities = [];

    [Theory]
    [InlineData(false, 90, null, new long[0])]
    [InlineData(false, 90, 3, new long[0])]
    [InlineData(false, 1, null, new long[] { 101 })]
    [InlineData(false, 1, 3, new long[] { 101 })]
    [InlineData(true, 90, 3, new long[0])]
    [InlineData(true, 91, 3, new long[0])]
    public void AdmittedEditReleasesOnlyTheEnrollmentsOfItsSpeakers(
        bool attendance,
        long speaker,
        int? capacity,
        long[] released
    )
    {
        var session = Programming(attendance);

        var effects = session
            .PlanEdit(Request(session, capacity), NoFacilities, Now)
            .Apply([Internal(90), Internal(speaker)], attendance);

        Assert.Equal(released, effects.ReleasedEnrollments.Select(x => x.Id));
        Assert.Empty(effects.RemovedSchedules);
        Assert.Equal(capacity, session.Capacity);
        Assert.Equal([11, 12], session.Schedules.Select(x => x.Id));
        Assert.Equal([111, 112], session.Schedules.Select(x => x.Instructor!.Id));
        Assert.True(session.IsTaughtBy(speaker));
    }

    [Theory]
    [InlineData(false, 1, 2)]
    [InlineData(true, 90, 2)]
    [InlineData(true, 1, 3)]
    [InlineData(true, 1, 2)]
    public void RejectedEditLeavesTheProgrammingUntouched(
        bool attendance,
        long speaker,
        int capacity
    )
    {
        var session = Programming(attendance);
        var before = State(session);
        var edit = session.PlanEdit(Request(session, capacity), NoFacilities, Now);

        Assert.Throws<InvalidOperationException>(() =>
            edit.Apply([Internal(90), Internal(speaker)], attendance)
        );

        Assert.Equal(before, State(session));
    }

    [Fact]
    public void AttendanceKnownOnlyByTheRepositoryProtectsTheStructure()
    {
        var session = Programming(attendance: false);
        var request = Request(session, capacity: null);
        request = request with { Schedules = [request.Schedules[1]] };
        var before = State(session);

        Assert.Throws<InvalidOperationException>(() =>
            session
                .PlanEdit(request, NoFacilities, Now)
                .Apply([Internal(90)], hasRecordedAttendance: true)
        );

        Assert.Equal(before, State(session));
    }

    [Fact]
    public void RemovingASessionReportsItAndKeepsTheOthers()
    {
        var session = Programming(attendance: false);
        var request = Request(session, capacity: null);
        request = request with { Schedules = [request.Schedules[1]] };

        var effects = session
            .PlanEdit(request, NoFacilities, Now)
            .Apply([Internal(90)], hasRecordedAttendance: false);

        Assert.Equal([11], effects.RemovedSchedules.Select(x => x.Id));
        Assert.Equal([12], session.Schedules.Select(x => x.Id));
    }

    [Fact]
    public void EvaluationsProtectTheRemovedSessionButNotAChangeOfSpeaker()
    {
        var session = Programming(attendance: false);
        session.Schedules.First().Instructor!.Evaluations.Add(new TrainingModuleEvaluation());
        var request = Request(session, capacity: null);
        var before = State(session);

        Assert.Throws<InvalidOperationException>(() =>
            session
                .PlanEdit(
                    request with
                    {
                        Schedules = [request.Schedules[1]],
                        IsRegistrationOpen = false,
                    },
                    NoFacilities,
                    Now
                )
                .Apply([Internal(1)], hasRecordedAttendance: false)
        );
        Assert.Equal(before, State(session));

        session
            .PlanEdit(request, NoFacilities, Now)
            .Apply([Internal(91), Internal(90)], hasRecordedAttendance: false);
        Assert.True(session.IsTaughtBy(91));
    }

    [Fact]
    public void SpeakerOfACancelledSessionKeepsTheirEnrollment()
    {
        var session = Programming(attendance: false);
        session.Schedules.First().Instructor!.PersonId = 1;
        session.CancelSchedule(11, Now, cancelledByUserId: 5, reason: null);
        var request = Request(session, capacity: null);

        var effects = session
            .PlanEdit(request with { Schedules = [request.Schedules[1]] }, NoFacilities, Now)
            .Apply([Internal(90)], hasRecordedAttendance: false);

        Assert.Empty(effects.ReleasedEnrollments);
        Assert.Equal([11, 12], session.Schedules.Select(x => x.Id));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ExternalSpeakerReleasesNobody(bool attendance)
    {
        var session = Programming(attendance);
        // Con la persona de un inscrito, solo el tipo evita la baja.
        var external = new Instructor(
            InstructorType.External,
            1,
            null,
            "Externa",
            "70000000",
            null
        );

        var effects = session
            .PlanEdit(Request(session, capacity: null), NoFacilities, Now)
            .Apply([Internal(90), external], attendance);

        Assert.Empty(effects.ReleasedEnrollments);
        Assert.Equal(3, session.Enrollments.Count);
        Assert.Equal(
            InstructorType.External,
            session.Schedules.Single(x => x.Id == 12).Instructor!.InstructorType
        );
    }

    [Fact]
    public void EverySessionNeedsItsSpeaker()
    {
        var session = Programming(attendance: false);
        var before = State(session);
        var edit = session.PlanEdit(Request(session, capacity: null), NoFacilities, Now);

        Assert.Throws<ArgumentException>(() =>
            edit.Apply([Internal(90)], hasRecordedAttendance: false)
        );

        Assert.Equal(before, State(session));
    }

    [Theory]
    [InlineData(10, 10, false)]
    [InlineData(11, 10, true)]
    [InlineData(null, 10, true)]
    [InlineData(null, null, false)]
    public void SmallestPlaceLimitsTheCapacity(int? capacity, int? smallest, bool rejected)
    {
        var session = Programming(attendance: false);
        var request = Request(session, capacity);
        request = request with
        {
            Schedules =
            [
                request.Schedules[0]! with
                {
                    FacilityId = 1,
                },
                request.Schedules[1]! with
                {
                    FacilityId = 2,
                },
            ],
        };
        var facilities = new Dictionary<long, Facility>
        {
            [1] = new() { Id = 1, Capacity = (short?)smallest },
            [2] = new() { Id = 2, Capacity = (short?)(smallest + 20) },
        };

        var error = Record.Exception(() => session.PlanEdit(request, facilities, Now));

        if (rejected)
            Assert.IsType<RequestValidationException>(error);
        else
            Assert.Null(error);
    }

    private static Instructor Internal(long personId) =>
        new(InstructorType.Internal, personId, personId, null, null, null);

    private static ProgrammingEditRequest Request(TrainingModuleSession session, int? capacity) =>
        new(
            [
                .. session.Schedules.Select(x => new ScheduleDetails(
                    x.Id,
                    x.SessionDate,
                    x.StartTime,
                    x.EndTime,
                    x.FacilityId,
                    x.CustomLocation,
                    x.PartNumber,
                    "Título nuevo",
                    x.Modality
                )),
            ],
            HasCapacity: true,
            capacity,
            IsRegistrationOpen: null
        );

    private static TrainingModuleSession Programming(bool attendance)
    {
        var session = new TrainingModuleSession { Id = 10, Capacity = 8 };
        foreach (var (id, date) in new[] { (11L, 1), (12L, 10) })
            session.Schedules.Add(
                new TrainingModuleSchedule
                {
                    Id = id,
                    Session = session,
                    SessionDate = new DateOnly(2026, 12, date),
                    StartTime = new TimeOnly(9, 0),
                    EndTime = new TimeOnly(12, 0),
                    Instructor = new TrainingModuleInstructor { Id = id + 100, PersonId = 90 },
                }
            );
        if (attendance)
            session.Schedules.First().AttendanceList = new AttendanceList();
        foreach (var person in new[] { 1L, 2L, 3L })
            session.Enrollments.Add(
                new TrainingModuleEnrollment { Id = 100 + person, PersonId = person }
            );
        return session;
    }

    private static string State(TrainingModuleSession session) =>
        string.Join(
            '|',
            session
                .Schedules.Select(x =>
                    $"{x.Id},{x.SessionDate:O},{x.PartTitle},{x.Instructor?.Id},{x.Instructor?.PersonId}"
                )
                .Append($"{session.Capacity},{session.IsRegistrationOpen}")
                .Append(string.Join(',', session.Enrollments.Select(x => x.Id)))
        );
}
