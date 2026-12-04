using DSC.Domain.Entities;
using DSC.Domain.Exceptions;

namespace DSC.UnitTests.Domain;

public class ScoutAffiliationTests
{
    private const long PersonId = 7;
    private static readonly DateOnly Today = new(2026, 12, 4);

    private static ScoutAffiliation Register(
        DateOnly startDate,
        DateOnly? endDate = null,
        bool isPrimary = true,
        params ScoutAffiliation[] history
    ) =>
        ScoutAffiliation.Register(
            PersonId,
            scoutGroupId: 1,
            branchId: 2,
            scoutPositionId: 3,
            startDate,
            endDate,
            isPrimary,
            Today,
            history
        );

    private static ScoutAffiliation Existing(long id, DateOnly? endDate, bool isPrimary = true) =>
        new()
        {
            Id = id,
            PersonId = PersonId,
            ScoutGroupId = 1,
            BranchId = 2,
            ScoutPositionId = 3,
            ValidFrom = new DateOnly(2020, 1, 1),
            ValidUntil = endDate,
            IsPrimary = isPrimary,
        };

    [Fact]
    public void RecordWithoutEndDateIsCurrent()
    {
        var record = Register(new DateOnly(2024, 3, 1));

        Assert.True(record.IsCurrent);
        Assert.Equal(PersonId, record.PersonId);
        Assert.Equal(new DateOnly(2024, 3, 1), record.ValidFrom);
        Assert.Null(record.ValidUntil);
    }

    [Fact]
    public void RecordWithEndDateIsNotCurrent()
    {
        var record = Register(new DateOnly(2020, 3, 1), new DateOnly(2023, 2, 28));

        Assert.False(record.IsCurrent);
    }

    [Theory]
    [InlineData("2024-03-01", "2024-02-29")]
    [InlineData("2026-12-05", null)]
    [InlineData("2024-03-01", "2026-12-05")]
    public void RejectsInvalidDates(string start, string? end)
    {
        Assert.Throws<InvalidBranchRecordDatesException>(() =>
            Register(DateOnly.Parse(start), end is null ? null : DateOnly.Parse(end))
        );
    }

    [Fact]
    public void AcceptsSameDayStartAndEndUpToToday()
    {
        var record = Register(Today, Today);

        Assert.False(record.IsCurrent);
    }

    [Fact]
    public void RejectsASecondCurrentPrimaryRecord()
    {
        Assert.Throws<CurrentPrimaryBranchExistsException>(() =>
            Register(new DateOnly(2025, 1, 1), history: Existing(1, endDate: null))
        );
    }

    [Fact]
    public void AllowsACurrentNonPrimaryRecordNextToTheCurrentPrimary()
    {
        var record = Register(
            new DateOnly(2025, 1, 1),
            isPrimary: false,
            history: Existing(1, endDate: null)
        );

        Assert.True(record.IsCurrent);
        Assert.False(record.IsPrimary);
    }

    [Fact]
    public void AllowsANewCurrentPrimaryWhenThePreviousPrimaryIsClosed()
    {
        var record = Register(
            new DateOnly(2025, 1, 1),
            history: Existing(1, endDate: new DateOnly(2024, 12, 31))
        );

        Assert.True(record.IsCurrent);
    }

    [Fact]
    public void CorrectingTheCurrentPrimaryDoesNotConflictWithItself()
    {
        var current = Existing(1, endDate: null);

        current.Correct(
            scoutGroupId: 4,
            branchId: 5,
            scoutPositionId: 6,
            new DateOnly(2021, 5, 1),
            endDate: null,
            isPrimary: true,
            Today,
            [current]
        );

        Assert.Equal(4, current.ScoutGroupId);
        Assert.Equal((short)5, current.BranchId);
        Assert.Equal((short)6, current.ScoutPositionId);
        Assert.Equal(new DateOnly(2021, 5, 1), current.ValidFrom);
    }

    [Fact]
    public void CorrectingAClosedRecordIntoACurrentPrimaryConflictsWithTheExistingOne()
    {
        var closed = Existing(1, endDate: new DateOnly(2022, 1, 1));
        var current = Existing(2, endDate: null);

        Assert.Throws<CurrentPrimaryBranchExistsException>(() =>
            closed.Correct(1, 2, 3, closed.ValidFrom, null, true, Today, [closed, current])
        );
    }

    [Fact]
    public void CorrectingRejectsInvalidDates()
    {
        var current = Existing(1, endDate: null);

        Assert.Throws<InvalidBranchRecordDatesException>(() =>
            current.Correct(1, 2, 3, Today.AddDays(1), null, true, Today, [current])
        );
    }

    [Fact]
    public void ClosingEndsTheRecord()
    {
        var current = Existing(1, endDate: null);

        current.Close(new DateOnly(2025, 6, 30), Today);

        Assert.False(current.IsCurrent);
        Assert.Equal(new DateOnly(2025, 6, 30), current.ValidUntil);
    }

    [Theory]
    [InlineData("2019-12-31")]
    [InlineData("2026-12-05")]
    public void ClosingRejectsAnEndBeforeTheStartOrInTheFuture(string end)
    {
        var current = Existing(1, endDate: null);

        Assert.Throws<InvalidBranchRecordDatesException>(() =>
            current.Close(DateOnly.Parse(end), Today)
        );
        Assert.True(current.IsCurrent);
    }
}
