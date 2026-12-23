using System.Net;
using DSC.UnitTests.Application;
using Microsoft.EntityFrameworkCore;

namespace DSC.UnitTests.Api;

[Collection("Training requirements PostgreSQL 3")]
public class ModuleApprovalHttpTests(RequirementsPostgres postgres)
    : AttendanceListHttpHost(postgres)
{
    [Fact]
    public async Task EarlierSessionDoesNotFinalizeProgramming()
    {
        Authenticate(Sara);
        using var response = await RecordAsync(PastSchedule, AllOf(true, true, true));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Empty(await db.ModuleApprovals.AsNoTracking().ToListAsync());
    }

    [Fact]
    public async Task ConcurrentLastAndEarlierListsLeaveOneCorrectApprovalPerEnrollment()
    {
        await db.Database.ExecuteSqlRawAsync(
            "UPDATE training_module_schedule SET session_date = '2026-12-03' WHERE id = 903"
        );
        Authenticate(Sara);
        using var today = await RecordAsync(TodaySchedule, AllOf(true, true, true));
        var results = await Task.WhenAll(
            RecordAsync(PastSchedule, AllOf(true, false, true)),
            RecordAsync(FutureSchedule, AllOf(true, true, true))
        );
        Assert.All(results, response => Assert.Equal(HttpStatusCode.Created, response.StatusCode));
        var approvals = await db
            .ModuleApprovals.AsNoTracking()
            .ToDictionaryAsync(a => a.TrainingModuleEnrollmentId);
        Assert.Equal(3, approvals.Count);
        Assert.True(approvals[AnaEnrollment].Approved);
        Assert.False(approvals[BetoEnrollment].Approved);
        Assert.True(approvals[LuisEnrollment].Approved);
        using var replay = await RecordAsync(FutureSchedule, AllOf(true, true, true));
        Assert.Equal(HttpStatusCode.Conflict, replay.StatusCode);
        Assert.Equal(3, await db.ModuleApprovals.CountAsync());
    }

    [Fact]
    public async Task RecordingLastSessionThenEarlierLists_RecalculatesEveryEnrollment()
    {
        await db.Database.ExecuteSqlRawAsync(
            "UPDATE training_module_schedule SET session_date = '2026-12-03' WHERE id = 903"
        );
        Authenticate(Sara);
        using var last = await RecordAsync(FutureSchedule, AllOf(true, true, true));
        Assert.True(
            last.StatusCode == HttpStatusCode.Created,
            await last.Content.ReadAsStringAsync()
        );
        Assert.Equal(3, await db.ModuleApprovals.CountAsync());
        Assert.All(
            await db.ModuleApprovals.AsNoTracking().ToListAsync(),
            a => Assert.False(a.Approved)
        );

        using var past = await RecordAsync(PastSchedule, AllOf(true, false, true));
        using var today = await RecordAsync(TodaySchedule, AllOf(true, true, true));
        Assert.Equal(HttpStatusCode.Created, past.StatusCode);
        Assert.Equal(HttpStatusCode.Created, today.StatusCode);
        var approvals = await db
            .ModuleApprovals.AsNoTracking()
            .ToDictionaryAsync(a => a.TrainingModuleEnrollmentId);
        Assert.Equal(3, approvals.Count);
        Assert.True(approvals[AnaEnrollment].Approved);
        Assert.False(approvals[BetoEnrollment].Approved);
        Assert.True(approvals[LuisEnrollment].Approved);
        Assert.Equal(new DateOnly(2026, 12, 3), approvals[LuisEnrollment].ApprovalDate);
    }
}
