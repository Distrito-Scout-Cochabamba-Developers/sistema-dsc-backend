using DSC.Domain.Services;
using DSC.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace DSC.UnitTests.Infrastructure;

public class KeyDateOptionsTests
{
    [Fact]
    public void MissingSectionUsesTheProcedureDefaults()
    {
        Assert.Equal(new KeyDateRules(), Resolve([]));
    }

    [Fact]
    public void EveryParameterIsConfigurable()
    {
        var rules = Resolve(
            new()
            {
                ["KeyDates:DeadlineMeeting"] = "5",
                ["KeyDates:RoversDeadlineMeeting"] = "9",
                ["KeyDates:MeetingsPerCycle"] = "10",
                ["KeyDates:DaysBetweenMeetings"] = "14",
                ["KeyDates:SecondSubmissionDays"] = "30",
                ["KeyDates:ThirdSubmissionYears"] = "2",
                ["KeyDates:WoodBadgeIAndIICycles"] = "2",
                ["KeyDates:WoodBadgeIIICycles"] = "3",
            }
        );

        Assert.Equal(
            new KeyDateRules
            {
                DeadlineMeeting = 5,
                RoversDeadlineMeeting = 9,
                MeetingsPerCycle = 10,
                DaysBetweenMeetings = 14,
                SecondSubmissionDays = 30,
                ThirdSubmissionYears = 2,
                WoodBadgeIAndIICycles = 2,
                WoodBadgeIIICycles = 3,
            },
            rules
        );
    }

    [Theory]
    [InlineData("KeyDates:MeetingsPerCycle", "0")]
    [InlineData("KeyDates:SecondSubmissionDays", "-1")]
    [InlineData("KeyDates:ThirdSubmissionYears", "uno")]
    [InlineData("KeyDates:DeadlineMeeting", "13")]
    [InlineData("KeyDates:RoversDeadlineMeeting", "13")]
    public void InvalidParametersNameTheOffendingKey(string key, string value)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Resolve(new() { [key] = value }));

        Assert.Contains(key, ex.Message);
    }

    private static KeyDateRules Resolve(Dictionary<string, string?> settings)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(
            new ConfigurationBuilder().AddInMemoryCollection(settings).Build()
        );
        services.AddInfrastructure();
        using var provider = services.BuildServiceProvider();
        return provider.GetRequiredService<KeyDateRules>();
    }
}
