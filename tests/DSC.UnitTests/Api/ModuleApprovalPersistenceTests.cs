using DSC.Domain.Entities;
using DSC.UnitTests.Application;
using Microsoft.EntityFrameworkCore;

namespace DSC.UnitTests.Api;

[Collection("Training requirements PostgreSQL")]
public class ModuleApprovalPersistenceTests(RequirementsPostgres postgres)
    : AttendanceListHttpHost(postgres)
{
    [Fact]
    public async Task ApprovalPersistsForRoverAndEnrollmentIsUnique()
    {
        db.ModuleApprovals.Add(
            new ModuleApproval
            {
                TrainingModuleEnrollmentId = LuisEnrollment,
                Approved = true,
                ApprovalDate = new DateOnly(2026, 12, 3),
                EvaluatedAt = Now.UtcDateTime,
            }
        );
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var saved = await db.ModuleApprovals.SingleAsync();
        Assert.True(saved.Approved);
        Assert.Equal(new DateOnly(2026, 12, 3), saved.ApprovalDate);
        db.ModuleApprovals.Add(
            new ModuleApproval
            {
                TrainingModuleEnrollmentId = LuisEnrollment,
                EvaluatedAt = Now.UtcDateTime,
            }
        );
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task ApprovalRequiresAnExistingEnrollment()
    {
        db.ModuleApprovals.Add(
            new ModuleApproval
            {
                TrainingModuleEnrollmentId = 999999,
                EvaluatedAt = Now.UtcDateTime,
            }
        );
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ApprovalDateMustMatchStatus(bool approved)
    {
        db.ModuleApprovals.Add(
            new ModuleApproval
            {
                TrainingModuleEnrollmentId = LuisEnrollment,
                Approved = approved,
                ApprovalDate = approved ? null : new DateOnly(2026, 12, 3),
                EvaluatedAt = Now.UtcDateTime,
            }
        );
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }
}
