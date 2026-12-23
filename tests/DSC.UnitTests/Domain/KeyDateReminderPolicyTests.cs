using DSC.Domain.Services;

namespace DSC.UnitTests.Domain;

public class KeyDateReminderPolicyTests
{
    private static readonly DateOnly Date = new(2027, 5, 8);

    [Theory]
    [InlineData(-8, null)]
    [InlineData(-7, KeyDateReminder.DueSoon)]
    [InlineData(0, KeyDateReminder.DueSoon)]
    [InlineData(1, KeyDateReminder.Overdue)]
    [InlineData(30, KeyDateReminder.Overdue)]
    [InlineData(31, null)]
    public void For_DependsOnlyOnTheDaysFromTheDate(int daysFromDate, KeyDateReminder? expected) =>
        Assert.Equal(
            expected,
            KeyDateReminderPolicy.For(Date, Date.AddDays(daysFromDate), dueSoonDays: 7)
        );

    [Fact]
    public void For_UsesTheConfiguredDueSoonDays()
    {
        Assert.Null(KeyDateReminderPolicy.For(Date, Date.AddDays(-4), dueSoonDays: 3));
        Assert.Equal(
            KeyDateReminder.DueSoon,
            KeyDateReminderPolicy.For(Date, Date.AddDays(-3), dueSoonDays: 3)
        );
    }
}
