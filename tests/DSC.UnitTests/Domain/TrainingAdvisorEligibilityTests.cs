using DSC.Domain.Entities;
using DSC.Domain.Enums;
using DSC.Domain.Services;

namespace DSC.UnitTests.Domain;

public class TrainingAdvisorEligibilityTests
{
    private static readonly DateTime Now = new(2026, 12, 5, 14, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void LeaderWithAdvisorLevelAndImIIIIsEligible()
    {
        var levels = new[] { Granted("ASESOR_PERSONAL_FORMACION"), Granted("IM III") };

        Assert.True(TrainingAdvisorEligibility.IsEligible(1, levels));
        Assert.Empty(TrainingAdvisorEligibility.MissingLevelCodes(levels));
    }

    [Theory]
    [InlineData("IM III", "ASESOR_PERSONAL_FORMACION")]
    [InlineData("ASESOR_PERSONAL_FORMACION", "IM III")]
    [InlineData("IM I-II", "ASESOR_PERSONAL_FORMACION")]
    public void LeaderMissingOneLevelIsNotEligible(string held, string missing)
    {
        var levels = new[] { Granted(held) };

        Assert.False(TrainingAdvisorEligibility.IsEligible(1, levels));
        Assert.Contains(missing, TrainingAdvisorEligibility.MissingLevelCodes(levels));
    }

    [Fact]
    public void WithdrawnLevelsAreIgnored()
    {
        var withdrawn = Granted("IM III");
        withdrawn.Withdraw("Otorgado por error", 2, Now);
        var levels = new[] { Granted("ASESOR_PERSONAL_FORMACION"), withdrawn };

        Assert.False(TrainingAdvisorEligibility.IsEligible(1, levels));
        Assert.Equal(["IM III"], TrainingAdvisorEligibility.MissingLevelCodes(levels));
    }

    [Fact]
    public void LeaderWithoutLevelsMissesBoth()
    {
        Assert.Equal(
            ["ASESOR_PERSONAL_FORMACION", "IM III"],
            TrainingAdvisorEligibility.MissingLevelCodes([])
        );
    }

    private static ScoutLeaderTrainingLevel Granted(string code)
    {
        var level = ScoutLeaderTrainingLevel.Grant(
            1,
            1,
            TrainingLevelOrigin.ManualRegistration,
            new DateOnly(2025, 8, 10),
            2,
            Now,
            null,
            null,
            new DateOnly(2026, 12, 5),
            []
        );
        level.TrainingLevel = new TrainingLevel(1, code, code, 1);
        return level;
    }
}
