namespace DSC.Domain.ValueObjects;

/// <summary>Si un inscrito asistió a una sesión.</summary>
public sealed record EnrollmentPresence(long EnrollmentId, bool Present);
