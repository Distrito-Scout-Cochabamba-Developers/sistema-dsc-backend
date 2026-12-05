using DSC.Domain.Services;
using DSC.Domain.ValueObjects;

namespace DSC.UnitTests.Domain;

public class PresentableModuleEvaluatorTests
{
    private static readonly DateOnly AsOf = new(2026, 12, 5);

    private static PresentableModuleCandidate Voluntary(
        DateOnly? approvalDate,
        params TrainingLevelId[] usedInLevels
    ) => new(approvalDate, [1], Mandatory: false, usedInLevels);

    [Fact]
    public void ModuleApprovedExactlyTwoYearsAgoIsPresentable()
    {
        Assert.True(
            PresentableModuleEvaluator.IsPresentable(Voluntary(new DateOnly(2024, 12, 5)), AsOf)
        );
    }

    [Fact]
    public void ModuleApprovedMoreThanTwoYearsAgoIsNotPresentable()
    {
        Assert.False(
            PresentableModuleEvaluator.IsPresentable(Voluntary(new DateOnly(2024, 12, 4)), AsOf)
        );
    }

    [Fact]
    public void VoluntaryModuleUsedInALevelIsNotPresentable()
    {
        Assert.False(
            PresentableModuleEvaluator.IsPresentable(Voluntary(new DateOnly(2026, 1, 10), 3), AsOf)
        );
    }

    [Fact]
    public void MandatoryModuleUsedInALevelRemainsPresentable()
    {
        var mandatory = new PresentableModuleCandidate(new DateOnly(2026, 1, 10), [1], true, [3]);

        Assert.True(PresentableModuleEvaluator.IsPresentable(mandatory, AsOf));
    }

    [Fact]
    public void ModuleOutsideTheLevelLineIsNotPresentableForThatLevel()
    {
        var module = Voluntary(new DateOnly(2026, 1, 10));

        Assert.True(PresentableModuleEvaluator.IsPresentableForLevel(module, 4, 1, AsOf));
        Assert.False(PresentableModuleEvaluator.IsPresentableForLevel(module, 4, 2, AsOf));
    }

    [Fact]
    public void VoluntaryModuleIsPresentableOnlyForTheLevelItWasUsedIn()
    {
        var module = Voluntary(new DateOnly(2026, 1, 10), 4);

        Assert.True(PresentableModuleEvaluator.IsPresentableForLevel(module, 4, 1, AsOf));
        Assert.False(PresentableModuleEvaluator.IsPresentableForLevel(module, 5, 1, AsOf));
    }

    [Fact]
    public void NotApprovedOrLaterApprovedModuleIsNotPresentable()
    {
        Assert.False(PresentableModuleEvaluator.IsPresentable(Voluntary(null), AsOf));
        Assert.False(
            PresentableModuleEvaluator.IsPresentable(Voluntary(new DateOnly(2026, 12, 6)), AsOf)
        );
    }

    [Theory]
    [InlineData("2026-12-06T03:59:00Z", true)]
    [InlineData("2026-12-06T04:00:00Z", false)]
    public void ClockEvaluatesOnTheCurrentBoliviaDate(string utcNow, bool presentable)
    {
        var clock = new FixedClock(DateTimeOffset.Parse(utcNow));

        Assert.Equal(
            presentable,
            PresentableModuleEvaluator.IsPresentable(Voluntary(new DateOnly(2024, 12, 5)), clock)
        );
    }

    private sealed class FixedClock(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
