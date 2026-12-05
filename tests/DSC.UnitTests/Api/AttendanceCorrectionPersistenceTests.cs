using DSC.Domain.Entities;
using DSC.UnitTests.Application;
using Microsoft.EntityFrameworkCore;

namespace DSC.UnitTests.Api;

[Collection("Training requirements PostgreSQL")]
public class AttendanceCorrectionPersistenceTests(RequirementsPostgres postgres)
    : AttendanceListHttpHost(postgres)
{
    [Fact]
    public async Task Correction_PersistsValuesAuthorAndEntry()
    {
        Authenticate(Diego);
        using var response = await RecordAsync(TodaySchedule, AllOf(true, false, true));
        response.EnsureSuccessStatusCode();
        var entry = await db.Set<AttendanceListEntry>()
            .SingleAsync(x => x.TrainingModuleEnrollmentId == BetoEnrollment);
        db.Set<AttendanceCorrection>()
            .Add(
                new AttendanceCorrection
                {
                    AttendanceListEntryId = entry.Id,
                    PreviousPresent = false,
                    NewPresent = true,
                    CorrectedByUserId = Sara.UserId,
                    CorrectedAt = Now.UtcDateTime,
                    Reason = "Planilla firmada",
                }
            );
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var saved = await db.Set<AttendanceCorrection>()
            .Include(x => x.AttendanceListEntry)
            .Include(x => x.CorrectedByUser)
            .SingleAsync();
        Assert.Equal(entry.Id, saved.AttendanceListEntry.Id);
        Assert.Equal(Sara.UserId, saved.CorrectedByUser.Id);
        Assert.False(saved.PreviousPresent);
        Assert.True(saved.NewPresent);
        Assert.Equal(Now.UtcDateTime, saved.CorrectedAt);
        Assert.Equal("Planilla firmada", saved.Reason);
    }
}
