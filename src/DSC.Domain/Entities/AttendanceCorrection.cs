namespace DSC.Domain.Entities;

public class AttendanceCorrection
{
    public const int ReasonMaxLength = 255;

    public long Id { get; set; }
    public long AttendanceListEntryId { get; set; }
    public bool PreviousPresent { get; set; }
    public bool NewPresent { get; set; }
    public long CorrectedByUserId { get; set; }
    public DateTime CorrectedAt { get; set; }
    public string? Reason { get; set; }
    public AttendanceListEntry AttendanceListEntry { get; set; } = null!;
    public User CorrectedByUser { get; set; } = null!;
}
