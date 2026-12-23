using DSC.Domain.Enums;
using DSC.Domain.Services;

namespace DSC.UnitTests.Domain;

public class KeyDateProgressTests
{
    private static readonly DateOnly Due = new(2027, 5, 8);

    [Theory]
    [InlineData(-8, KeyDateStatus.Upcoming, false)]
    [InlineData(-7, KeyDateStatus.DueSoon, false)]
    [InlineData(0, KeyDateStatus.DueSoon, false)]
    [InlineData(1, KeyDateStatus.Overdue, true)]
    public void PendingSubmission(int daysFromDue, KeyDateStatus status, bool overdue) =>
        Assert.Equal(
            new KeyDateProgress(Due, status, overdue),
            KeyDateProgress.ForSubmission(Due, null, Due.AddDays(daysFromDue), dueSoonDays: 7)
        );

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    public void MadeSubmissionIsMetAndRemembersIfItWasLate(int daysFromDue, bool overdue) =>
        Assert.Equal(
            new KeyDateProgress(Due, KeyDateStatus.Met, overdue),
            KeyDateProgress.ForSubmission(
                Due,
                Due.AddDays(daysFromDue),
                Due.AddYears(1),
                dueSoonDays: 7
            )
        );

    [Theory]
    [InlineData(-8, KeyDateStatus.Upcoming)]
    [InlineData(-7, KeyDateStatus.DueSoon)]
    [InlineData(0, KeyDateStatus.DueSoon)]
    [InlineData(1, KeyDateStatus.Met)]
    public void CycleEndIsNeverOverdue(int daysFromDue, KeyDateStatus status) =>
        Assert.Equal(
            new KeyDateProgress(Due, status, false),
            KeyDateProgress.ForCycleEnd(Due, Due.AddDays(daysFromDue), dueSoonDays: 7)
        );
}
