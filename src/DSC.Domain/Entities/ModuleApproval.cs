namespace DSC.Domain.Entities;

public class ModuleApproval
{
    public long Id { get; set; }
    public long TrainingModuleEnrollmentId { get; set; }
    public bool Approved { get; set; }
    public DateOnly? ApprovalDate { get; set; }
    public DateTime EvaluatedAt { get; set; }
    public TrainingModuleEnrollment Enrollment { get; set; } = null!;
}
