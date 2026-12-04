namespace DSC.Domain.Enums;

/// <summary>
/// Tipo de disertante asignado a una sesión de formación.
/// </summary>
public enum InstructorType
{
    /// <summary>Dirigente con cuenta activa en el sistema.</summary>
    Internal = 1,

    /// <summary>Disertante externo sin cuenta de usuario.</summary>
    External = 2,
}
