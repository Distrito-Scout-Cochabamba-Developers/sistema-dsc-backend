using DSC.Domain.Entities;
using DSC.Domain.Services;

namespace DSC.UnitTests.Domain;

public class ModuleApprovalEvaluatorTests
{
    [Fact]
    public void CancelledSessionDoesNotPreventApproval()
    {
        var result = ModuleApprovalEvaluator.Evaluate([
            new(new DateOnly(2026, 12, 1), false, true),
            new(new DateOnly(2026, 12, 5), true, false),
            new(new DateOnly(2026, 12, 3), false, true),
        ]);

        Assert.NotNull(result);
        Assert.True(result.Approved);
        Assert.Equal(new DateOnly(2026, 12, 3), result.ApprovalDate);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(null)]
    public void AbsenceOrUnrecordedAttendanceIsNotApproved(bool? present)
    {
        var result = ModuleApprovalEvaluator.Evaluate([
            new(new DateOnly(2026, 12, 1), false, present),
        ]);
        Assert.NotNull(result);
        Assert.False(result.Approved);
        Assert.Null(result.ApprovalDate);
    }

    [Fact]
    public void NoActiveSessionsCannotBeEvaluated()
    {
        Assert.Null(ModuleApprovalEvaluator.Evaluate([]));
        Assert.Null(ModuleApprovalEvaluator.Evaluate([new(new DateOnly(2026, 12, 1), true, true)]));
    }

    [Fact]
    public void RoverWithoutAccountIsEvaluatedUsingAttendanceOnly()
    {
        var result = ModuleApprovalEvaluator.Evaluate([
            new(new DateOnly(2026, 12, 1), false, true),
        ]);
        Assert.NotNull(result);
        Assert.True(result.Approved);
        Assert.Equal(new DateOnly(2026, 12, 1), result.ApprovalDate);
    }

    private static readonly DateTimeOffset DayBefore = new(2026, 11, 30, 16, 0, 0, TimeSpan.Zero);

    private static TrainingModuleSchedule Session(long id, int day, bool? present) =>
        new()
        {
            Id = id,
            SessionDate = new DateOnly(2026, 12, day),
            StartTime = new TimeOnly(9, 0),
            EndTime = new TimeOnly(12, 0),
            AttendanceList = present is { } value
                ? new AttendanceList
                {
                    Entries =
                    [
                        new AttendanceListEntry { TrainingModuleEnrollmentId = 1, Present = value },
                    ],
                }
                : null,
        };

    private static TrainingModuleSession Programming(params TrainingModuleSchedule[] sessions) =>
        new()
        {
            Status = new TrainingModuleSessionStatus { Code = "PLANNED" },
            Schedules = [.. sessions],
            Enrollments = [new TrainingModuleEnrollment { Id = 1 }],
        };

    [Fact]
    public void ProgrammingIsNotEvaluatedUntilItsLastSessionIsRecorded()
    {
        Assert.Empty(
            ModuleApprovalEvaluator.EvaluateProgramming(
                Programming(Session(2, 5, null), Session(1, 1, true))
            )
        );
    }

    [Fact]
    public void ListsRecordedOutOfOrderDoNotApproveWhileOneIsMissing()
    {
        var pending = Session(1, 1, null);
        var programming = Programming(Session(2, 5, true), pending);
        Assert.False(ModuleApprovalEvaluator.EvaluateProgramming(programming)[1].Approved);

        pending.AttendanceList = Session(1, 1, true).AttendanceList;

        Assert.Equal(
            new ModuleApprovalResult(true, new DateOnly(2026, 12, 5)),
            ModuleApprovalEvaluator.EvaluateProgramming(programming)[1]
        );
    }

    [Fact]
    public void CancellingTheLastSessionClosesTheProgrammingWithThePreviousOne()
    {
        var programming = Programming(Session(1, 1, true), Session(2, 5, null));

        programming.CancelSchedule(2, DayBefore, 803, null);

        Assert.Equal(
            new ModuleApprovalResult(true, new DateOnly(2026, 12, 1)),
            ModuleApprovalEvaluator.EvaluateProgramming(programming)[1]
        );
    }

    [Fact]
    public void ProgrammingWithoutActiveSessionsIsNotEvaluated()
    {
        var programming = Programming(Session(1, 1, null));
        programming.CancelSchedule(1, DayBefore, 803, null);
        Assert.Empty(ModuleApprovalEvaluator.EvaluateProgramming(programming));
    }
}
