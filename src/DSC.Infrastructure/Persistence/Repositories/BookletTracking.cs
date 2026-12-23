using DSC.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace DSC.Infrastructure.Persistence.Repositories;

internal static class BookletTracking
{
    /// <summary>
    /// Olvida las copias rastreadas del cuadernillo: EF no refresca una entidad ya rastreada al volver a
    /// consultarla, y tras esperar el bloqueo esos valores pueden ser viejos.
    /// </summary>
    public static void ForgetBooklet(this ScoutDbContext dbContext, long bookletId)
    {
        var advisories = dbContext
            .ChangeTracker.Entries<Advisory>()
            .Where(x => x.Entity.BookletId == bookletId)
            .ToArray();
        var advisoryIds = advisories.Select(x => x.Entity.Id).ToHashSet();
        var changes = dbContext
            .ChangeTracker.Entries<AdvisoryChange>()
            .Where(x => advisoryIds.Contains(x.Entity.AdvisoryId))
            .ToArray();
        var submissions = dbContext
            .ChangeTracker.Entries<Submission>()
            .Where(x => x.Entity.BookletId == bookletId)
            .ToArray();
        var submissionIds = submissions.Select(x => x.Entity.Id).ToHashSet();
        var files = dbContext
            .ChangeTracker.Entries<SubmissionFile>()
            .Where(x => submissionIds.Contains(x.Entity.SubmissionId))
            .ToArray();
        var reviews = dbContext
            .ChangeTracker.Entries<SubmissionReview>()
            .Where(x => submissionIds.Contains(x.Entity.SubmissionId))
            .ToArray();
        var reviewIds = reviews.Select(x => x.Entity.Id).ToHashSet();
        var observations = dbContext
            .ChangeTracker.Entries<FileObservation>()
            .Where(x => reviewIds.Contains(x.Entity.ReviewId))
            .ToArray();
        var moduleChecks = dbContext
            .ChangeTracker.Entries<SubmissionModuleCheck>()
            .Where(x => submissionIds.Contains(x.Entity.SubmissionId))
            .ToArray();
        var presentedModules = dbContext
            .ChangeTracker.Entries<PresentedModule>()
            .Where(x => submissionIds.Contains(x.Entity.SubmissionId))
            .ToArray();
        var assignments = dbContext
            .ChangeTracker.Entries<ReviewAssignment>()
            .Where(x => x.Entity.BookletId == bookletId)
            .ToArray();
        var assignmentIds = assignments.Select(x => x.Entity.Id).ToHashSet();
        var assignmentChanges = dbContext
            .ChangeTracker.Entries<ReviewAssignmentChange>()
            .Where(x => assignmentIds.Contains(x.Entity.AssignmentId))
            .ToArray();
        var booklets = dbContext
            .ChangeTracker.Entries<Booklet>()
            .Where(x => x.Entity.Id == bookletId)
            .ToArray();

        foreach (var entry in assignmentChanges)
            entry.State = EntityState.Detached;
        foreach (var entry in assignments)
            entry.State = EntityState.Detached;
        foreach (var entry in presentedModules)
            entry.State = EntityState.Detached;
        foreach (var entry in moduleChecks)
            entry.State = EntityState.Detached;
        foreach (var entry in observations)
            entry.State = EntityState.Detached;
        foreach (var entry in reviews)
            entry.State = EntityState.Detached;
        foreach (var entry in files)
            entry.State = EntityState.Detached;
        foreach (var entry in submissions)
            entry.State = EntityState.Detached;
        foreach (var entry in changes)
            entry.State = EntityState.Detached;
        foreach (var entry in advisories)
            entry.State = EntityState.Detached;
        foreach (var entry in booklets)
            entry.State = EntityState.Detached;
    }
}
