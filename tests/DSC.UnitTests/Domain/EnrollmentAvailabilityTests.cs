using DSC.Domain.Entities;
using DSC.Domain.Enums;
using DSC.Domain.Exceptions;

namespace DSC.UnitTests.Domain;

public class EnrollmentAvailabilityTests
{
    private static readonly DateOnly Day = new(2026, 12, 16);

    /// <summary>12:30 en Bolivia.</summary>
    private static readonly DateTimeOffset End = new(2026, 12, 16, 16, 30, 0, TimeSpan.Zero);

    private static TrainingModuleSession Programming(string status = "OPEN") =>
        new()
        {
            Id = 1,
            Status = new TrainingModuleSessionStatus { Code = status },
            Schedules =
            [
                Schedule(10, Day.AddDays(-7), partNumber: 2),
                Schedule(11, Day, partNumber: 1),
            ],
        };

    private static TrainingModuleSchedule Schedule(long id, DateOnly date, short partNumber) =>
        new()
        {
            Id = id,
            SessionDate = date,
            StartTime = new TimeOnly(8, 30),
            EndTime = new TimeOnly(12, 30),
            PartNumber = partNumber,
        };

    [Fact]
    public void ClosesExactlyWhenTheLastSessionEnds()
    {
        var programming = Programming();

        programming.EnsureCanEnroll(5, End.AddSeconds(-1));

        Assert.Throws<SessionFinishedException>(() => programming.EnsureCanEnroll(5, End));
    }

    [Fact]
    public void ACancelledLastSessionBringsTheEndForward()
    {
        var programming = Programming();
        programming.CancelSchedule(11, End.AddDays(-10), 3, null);

        Assert.Null(programming.GetEnrollmentBlock(End.AddDays(-7).AddSeconds(-1)));
        Assert.Equal(EnrollmentBlock.Finished, programming.GetEnrollmentBlock(End.AddDays(-7)));
    }

    [Fact]
    public void WithoutSessionsLeftItCountsAsCancelled()
    {
        var programming = Programming();
        programming.CancelSchedule(10, End.AddDays(-10), 3, null);
        programming.CancelSchedule(11, End.AddDays(-10), 3, null);

        Assert.Equal(EnrollmentBlock.Cancelled, programming.GetEnrollmentBlock(End.AddDays(-10)));
    }

    [Theory]
    [InlineData("CANCELLED", EnrollmentBlock.Cancelled)]
    [InlineData("CLOSED", EnrollmentBlock.Finished)]
    public void TheAdministrativeStatusStillCloses(string status, EnrollmentBlock expected) =>
        Assert.Equal(expected, Programming(status).GetEnrollmentBlock(End.AddDays(-10)));

    [Fact]
    public void ManualClosingRecordedAttendanceAndCapacityAlsoClose()
    {
        var now = End.AddDays(-10);
        var closed = Programming();
        closed.IsRegistrationOpen = false;
        var recorded = Programming();
        recorded.Schedules.First().AttendanceList = new AttendanceList();
        var full = Programming();
        full.Capacity = 1;
        full.Enrollments.Add(new TrainingModuleEnrollment { PersonId = 5 });

        Assert.Equal(EnrollmentBlock.RegistrationClosed, closed.GetEnrollmentBlock(now));
        Assert.Equal(EnrollmentBlock.AttendanceRecorded, recorded.GetEnrollmentBlock(now));
        Assert.Equal(EnrollmentBlock.Full, full.GetEnrollmentBlock(now));
        Assert.Throws<AlreadyEnrolledException>(() => full.EnsureCanEnroll(5, now));
        Assert.Throws<SessionFullException>(() => full.EnsureCanEnroll(6, now));
    }

    private static TrainingModuleSession ProgrammingTaughtBy(long personId)
    {
        var programming = Programming();
        programming.Schedules.First().Instructor = new TrainingModuleInstructor
        {
            InstructorType = InstructorType.Internal,
            PersonId = personId,
        };
        return programming;
    }

    [Fact]
    public void AnInternalSpeakerCannotEnrollEvenIfTheyTeachOnlyOneSession()
    {
        var programming = ProgrammingTaughtBy(5);
        var now = End.AddDays(-10);

        Assert.Throws<InstructorCannotEnrollException>(() => programming.EnsureCanEnroll(5, now));
        programming.EnsureCanEnroll(6, now);

        programming.Capacity = 0;
        Assert.Throws<InstructorCannotEnrollException>(() => programming.EnsureCanEnroll(5, now));
    }

    [Fact]
    public void ASpeakerWhoseOnlySessionWasCancelledCanEnroll()
    {
        var programming = ProgrammingTaughtBy(5);
        programming.CancelSchedule(10, End.AddDays(-10), 3, null);

        programming.EnsureCanEnroll(5, End.AddDays(-10));
    }

    /// <summary>08:30 en Bolivia de la primera sesión.</summary>
    private static readonly DateTimeOffset FirstStart = End.AddDays(-7).AddHours(-4);

    private static TrainingModuleSession ProgrammingWithEnrolled(string status = "OPEN")
    {
        var programming = Programming(status);
        programming.Enrollments.Add(new TrainingModuleEnrollment { Id = 50, PersonId = 5 });
        programming.Enrollments.Add(new TrainingModuleEnrollment { Id = 60, PersonId = 6 });
        return programming;
    }

    [Fact]
    public void AnEnrollmentCanBeCancelledUntilTheFirstSessionStarts()
    {
        var programming = ProgrammingWithEnrolled();

        Assert.Equal(50, programming.EnsureCanCancelEnrollment(5, FirstStart.AddSeconds(-1)).Id);
        Assert.Throws<EnrollmentCancellationAfterStartException>(() =>
            programming.EnsureCanCancelEnrollment(5, FirstStart)
        );
    }

    [Fact]
    public void ACancelledFirstSessionMovesTheLimitToTheNextOne()
    {
        var programming = ProgrammingWithEnrolled();
        programming.CancelSchedule(10, FirstStart.AddDays(-1), 3, null);
        var nextStart = FirstStart.AddDays(7);

        Assert.Null(programming.GetEnrollmentCancellationBlock(nextStart.AddSeconds(-1)));
        Assert.Equal(
            EnrollmentBlock.Started,
            programming.GetEnrollmentCancellationBlock(nextStart)
        );
    }

    [Fact]
    public void ClosedRegistrationOrFullCapacityDoNotPreventCancelling()
    {
        var programming = ProgrammingWithEnrolled();
        programming.IsRegistrationOpen = false;
        programming.Capacity = 2;

        Assert.Null(programming.GetEnrollmentCancellationBlock(FirstStart.AddDays(-1)));
    }

    [Fact]
    public void RecordedAttendancePreventsCancellingEvenBeforeTheStart()
    {
        var programming = ProgrammingWithEnrolled();
        programming.Schedules.First().AttendanceList = new AttendanceList();

        Assert.Throws<EnrollmentCancellationAttendanceRecordedException>(() =>
            programming.EnsureCanCancelEnrollment(5, FirstStart.AddHours(-1))
        );
    }

    [Theory]
    [InlineData("CANCELLED", typeof(SessionCancelledException))]
    [InlineData("CLOSED", typeof(SessionFinishedException))]
    public void TheAdministrativeStatusPreventsCancelling(string status, Type expected) =>
        Assert.Throws(
            expected,
            () =>
                ProgrammingWithEnrolled(status).EnsureCanCancelEnrollment(5, FirstStart.AddDays(-1))
        );

    [Fact]
    public void AFinishedProgrammingPreventsCancelling() =>
        Assert.Throws<SessionFinishedException>(() =>
            ProgrammingWithEnrolled().EnsureCanCancelEnrollment(5, End)
        );

    [Fact]
    public void SomeoneNotEnrolledHasNothingToCancel() =>
        Assert.Throws<KeyNotFoundException>(() =>
            ProgrammingWithEnrolled().EnsureCanCancelEnrollment(7, FirstStart.AddDays(-1))
        );
}
