namespace DSC.Domain.Enums;

public enum TrainingLevelOrigin
{
    /// <summary>Asignado a mano por el Responsable de Formación Distrital (<c>MANUAL_REGISTRATION</c>).</summary>
    ManualRegistration = 1,

    /// <summary>Confirmación de nivel tras el tercer envío aprobado (<c>LEVEL_CONFIRMATION</c>).</summary>
    LevelConfirmation = 2,
}
