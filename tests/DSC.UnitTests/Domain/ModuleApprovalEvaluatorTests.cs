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
}
