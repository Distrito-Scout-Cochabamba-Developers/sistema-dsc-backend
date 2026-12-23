using DSC.Domain.Enums;
using DSC.Domain.Exceptions;

namespace DSC.Domain.Entities;

/// <summary>
/// Cambio registrado en el ciclo de vida de un vínculo de asesoría (quién, cuándo y motivo opcional).
/// </summary>
public class AdvisoryChange
{
    public const int ReasonMaxLength = 500;

    public long Id { get; private set; }
    public long AdvisoryId { get; private set; }
    public AdvisoryStatus Status { get; private set; }
    public long ChangedByPersonId { get; private set; }
    public DateTime ChangedAt { get; private set; }
    public string? Reason { get; private set; }

    public Advisory Advisory { get; private set; } = null!;
    public Person ChangedBy { get; private set; } = null!;

    private AdvisoryChange() { }

    internal static AdvisoryChange Create(
        Advisory advisory,
        AdvisoryStatus status,
        long changedByPersonId,
        DateTime changedAtUtc,
        string? reason
    )
    {
        if (changedByPersonId <= 0)
            throw new DomainException("La persona que registra el cambio es obligatoria.");

        return new AdvisoryChange
        {
            AdvisoryId = advisory.Id,
            Advisory = advisory,
            Status = status,
            ChangedByPersonId = changedByPersonId,
            ChangedAt = changedAtUtc,
            Reason = NormalizeReason(reason),
        };
    }

    internal static string? NormalizeReason(string? reason)
    {
        if (string.IsNullOrWhiteSpace(reason))
            return null;

        var trimmed = reason.Trim();
        if (trimmed.Length > ReasonMaxLength)
            throw new InvalidAdvisoryReasonException(ReasonMaxLength);

        return trimmed;
    }
}
