using DSC.Domain.Entities;
using DSC.Domain.Services;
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
            ModuleApproval.Create(
                LuisEnrollment,
                new ModuleApprovalResult(true, new DateOnly(2026, 12, 3)),
                Now.UtcDateTime
            )
        );
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var saved = await db.ModuleApprovals.SingleAsync();
        Assert.True(saved.Approved);
        Assert.Equal(new DateOnly(2026, 12, 3), saved.ApprovalDate);
        db.ModuleApprovals.Add(
            ModuleApproval.Create(
                LuisEnrollment,
                new ModuleApprovalResult(false, null),
                Now.UtcDateTime
            )
        );
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task ApprovalRequiresAnExistingEnrollment()
    {
        db.ModuleApprovals.Add(
            ModuleApproval.Create(999999, new ModuleApprovalResult(false, null), Now.UtcDateTime)
        );
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ApprovalDateMustMatchStatus(bool approved)
    {
        db.ModuleApprovals.Add(
            ModuleApproval.Create(
                LuisEnrollment,
                new ModuleApprovalResult(approved, approved ? null : new DateOnly(2026, 12, 3)),
                Now.UtcDateTime
            )
        );
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }
}
