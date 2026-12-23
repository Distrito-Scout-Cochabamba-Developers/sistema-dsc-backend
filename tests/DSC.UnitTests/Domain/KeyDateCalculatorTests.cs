using DSC.Domain.Entities;
using DSC.Domain.Services;

namespace DSC.UnitTests.Domain;

public class KeyDateCalculatorTests
{
    private static readonly DateOnly FirstSubmission = new(2027, 3, 6);

    [Theory]
    [InlineData(
        "IM I-II",
        BranchCodes.Cubs,
        "2027-01-30",
        "2027-04-17",
        "2027-05-08",
        "2028-01-30"
    )]
    [InlineData(
        "IM I-II",
        BranchCodes.Rovers,
        "2027-01-16",
        "2027-04-03",
        "2027-04-24",
        "2028-01-16"
    )]
    [InlineData("IM III", BranchCodes.Cubs, "2026-11-07", "2027-04-17", "2027-05-08", "2027-11-07")]
    [InlineData(
        "IM III",
        BranchCodes.Rovers,
        "2026-10-24",
        "2027-04-03",
        "2027-04-24",
        "2027-10-24"
    )]
    public void DatesAreEstimatedFromTheFirstSubmission(
        string levelCode,
        string branchCode,
        string start,
        string cycleEnd,
        string secondSubmission,
        string thirdSubmission
    )
    {
        var dates = KeyDateCalculator.Calculate(
            FirstSubmission,
            levelCode,
            branchCode,
            new KeyDateRules()
        );

        Assert.Equal(
            new KeyDates(
                DateOnly.Parse(start),
                DateOnly.Parse(cycleEnd),
                DateOnly.Parse(secondSubmission),
                DateOnly.Parse(thirdSubmission)
            ),
            dates
        );
    }

    [Fact]
    public void EveryParameterChangesTheEstimate()
    {
        var rules = new KeyDateRules
        {
            DeadlineMeeting = 3,
            MeetingsPerCycle = 10,
            DaysBetweenMeetings = 14,
            SecondSubmissionDays = 5,
            ThirdSubmissionYears = 2,
            WoodBadgeIIICycles = 3,
        };

        var dates = KeyDateCalculator.Calculate(
            FirstSubmission,
            "IM III",
            BranchCodes.Scouts,
            rules
        );

        var start = FirstSubmission.AddDays(-14 * 22);
        var cycleEnd = start.AddDays(14 * 29);
        Assert.Equal(new KeyDates(start, cycleEnd, cycleEnd.AddDays(5), start.AddYears(2)), dates);
    }

    [Fact]
    public void LevelsWithoutBookletAreRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            KeyDateCalculator.Calculate(
                FirstSubmission,
                "NIVEL_GRUPO",
                BranchCodes.Cubs,
                new KeyDateRules()
            )
        );
    }
}
