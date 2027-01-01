using DSC.Domain.Enums;

namespace DSC.Domain.Entities;

/// <summary>
/// Representa la identidad central e intrínseca de una persona (datos biológicos y civiles).
/// </summary>
public class Person
{
    public long Id { get; set; }
    public string IdCard { get; set; } = string.Empty;
    public string? IdCardExtension { get; set; }
    public string FirstName { get; set; } = string.Empty;
    public string? MiddleName { get; set; }
    public string FirstLastName { get; set; } = string.Empty;
    public string? SecondLastName { get; set; }
    public GenderType? Gender { get; set; }
    public DateOnly? BirthDate { get; set; }
    public long? PhotoFileId { get; set; }
    public short PersonStatusId { get; set; }
    public bool IsProfileComplete { get; set; }
    public string? FormationCondition { get; set; }

    /// <summary>
    /// Nombre completo computado.
    /// </summary>
    public string FullName =>
        string.Join(
            " ",
            new[] { FirstName, MiddleName, FirstLastName, SecondLastName }.Where(s =>
                !string.IsNullOrWhiteSpace(s)
            )
        );

    // Navegación
    public FileAsset? PhotoFile { get; set; }
    public PersonStatus PersonStatus { get; set; } = null!;
    public User? User { get; set; }
    public ScoutLeader? ScoutLeader { get; set; }
    public ICollection<PersonContactMechanism> ContactMechanisms { get; set; } = [];
    public ICollection<ScoutAffiliation> Affiliations { get; set; } = [];
    public ICollection<TrainingModuleInstructor> InstructorAssignments { get; set; } = [];
    public ICollection<TrainingModuleEnrollment> Enrollments { get; set; } = [];
    public ICollection<TrainingModuleLessonPlanTemplate> LessonPlanTemplates { get; set; } = [];
    public ICollection<TrainingModuleLessonPlan> LessonPlans { get; set; } = [];
    public ICollection<TrainingModuleEvaluation> GivenEvaluations { get; set; } = [];

    /// <summary>Convierte a la persona en dirigente sin alterar su identidad ni sus inscripciones.</summary>
    public void BecomeLeader(string firstName, string lastName)
    {
        FirstName = firstName;
        FirstLastName = lastName;
        FormationCondition = FormationConditionCodes.Leader;
        ScoutLeader ??= new ScoutLeader();
    }

    /// <summary>Deja un único contacto principal vigente para ese tipo y propósito.</summary>
    public void SetPrimaryContact(short typeId, short purposeId, string value, DateOnly today)
    {
        var current = ContactMechanisms
            .Where(c =>
                c.ContactMechanismTypeId == typeId
                && c.ContactPurposeTypeId == purposeId
                && c.ValidFrom <= today
                && (c.ValidUntil is null || c.ValidUntil >= today)
            )
            .ToArray();
        var primary = current.FirstOrDefault(c => c.IsPrimary) ?? current.FirstOrDefault();
        if (primary is null)
        {
            primary = new PersonContactMechanism
            {
                ContactMechanismTypeId = typeId,
                ContactPurposeTypeId = purposeId,
                ValidFrom = today,
            };
            ContactMechanisms.Add(primary);
        }
        foreach (var contact in current)
            contact.IsPrimary = false;
        primary.IsPrimary = true;
        primary.ContactValue = value;
    }
}
