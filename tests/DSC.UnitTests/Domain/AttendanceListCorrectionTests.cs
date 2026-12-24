using DSC.Domain.Entities;
using DSC.Domain.Exceptions;

namespace DSC.UnitTests.Domain;

public class AttendanceListCorrectionTests
{
    private static readonly DateTime CorrectedAt = new(2026, 12, 3, 16, 0, 0, DateTimeKind.Utc);

    private static AttendanceList List() =>
        new()
        {
            Entries =
            [
                new AttendanceListEntry(false) { Id = 11, TrainingModuleEnrollmentId = 1 },
                new AttendanceListEntry(true) { Id = 12, TrainingModuleEnrollmentId = 2 },
            ],
        };

    [Fact]
    public void ChangesOnlyTheDifferentEntriesAndLeavesARecordOfEach()
    {
        var list = List();

        var correction = Assert.Single(
            list.Correct([new(1, true), new(2, true)], "Planilla", 803, CorrectedAt)
        );

        Assert.All(list.Entries, entry => Assert.True(entry.Present));
        Assert.Equal(11, correction.AttendanceListEntryId);
        Assert.False(correction.PreviousPresent);
        Assert.True(correction.NewPresent);
        Assert.Equal("Planilla", correction.Reason);
        Assert.Equal(803, correction.CorrectedByUserId);
        Assert.Equal(CorrectedAt, correction.CorrectedAt);
    }

    [Fact]
    public void AnInvalidCorrectionChangesNothing()
    {
        var list = List();

        Assert.Throws<InvalidAttendanceEntriesException>(() =>
            list.Correct([new(1, true), new(3, true)], null, 803, CorrectedAt)
        );
        Assert.Throws<InvalidAttendanceEntriesException>(() =>
            list.Correct([new(1, true), new(1, false)], null, 803, CorrectedAt)
        );
        Assert.Throws<InvalidAttendanceEntriesException>(() =>
            list.Correct([new(1, true)], new string('x', 256), 803, CorrectedAt)
        );
        Assert.Throws<NoAttendanceChangesException>(() =>
            list.Correct([new(1, false)], null, 803, CorrectedAt)
        );
        Assert.Equal([false, true], list.Entries.Select(entry => entry.Present));
    }
}
