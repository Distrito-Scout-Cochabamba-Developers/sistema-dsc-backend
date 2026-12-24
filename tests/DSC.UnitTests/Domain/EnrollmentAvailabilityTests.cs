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
}
