using DSC.Domain.Services;

namespace DSC.Domain.Entities;

public class ModuleApproval
{
    public long Id { get; private set; }
    public long TrainingModuleEnrollmentId { get; private set; }
    public bool Approved { get; private set; }
    public DateOnly? ApprovalDate { get; private set; }
    public DateTime EvaluatedAt { get; private set; }
    public TrainingModuleEnrollment Enrollment { get; private set; } = null!;

    private ModuleApproval() { }

    public static ModuleApproval Create(
        long enrollmentId,
        ModuleApprovalResult result,
        DateTime evaluatedAt
    )
    {
        var approval = new ModuleApproval { TrainingModuleEnrollmentId = enrollmentId };
        approval.Apply(result, evaluatedAt);
        return approval;
    }

    public void Apply(ModuleApprovalResult result, DateTime evaluatedAt)
    {
        Approved = result.Approved;
        ApprovalDate = result.ApprovalDate;
        EvaluatedAt = evaluatedAt;
    }
}
