using DSC.Domain.Services;

namespace DSC.Domain.Entities;

public class ModuleApproval
{
    public long Id { get; set; }
    public long TrainingModuleEnrollmentId { get; set; }
    public bool Approved { get; set; }
    public DateOnly? ApprovalDate { get; set; }
    public DateTime EvaluatedAt { get; set; }
    public TrainingModuleEnrollment Enrollment { get; set; } = null!;

    public void Apply(ModuleApprovalResult result, DateTime evaluatedAt)
    {
        Approved = result.Approved;
        ApprovalDate = result.ApprovalDate;
        EvaluatedAt = evaluatedAt;
    }
}
