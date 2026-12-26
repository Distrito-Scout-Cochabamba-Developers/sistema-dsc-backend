using DSC.Domain.Entities;
using DSC.Domain.Enums;
using DSC.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace DSC.Seeder;

/// <summary>
/// Programaciones para revisar la interfaz (<c>--demo-modulos</c>), una por cada estado visible. Empiezan
/// una hora después de ejecutarse; cada ejecución reemplaza las de la anterior.
/// </summary>
public static class CalendarDemoSeeder
{
    /// <summary>Identifica en el historial las programaciones propias; la interfaz no lo muestra.</summary>
    public const string Marker = "seed:demo-modulos";

    private const string House = "Casa Distrital Cochabamba";
    private const string Hall = "Salón Principal Casa Distrital";
    private static readonly TimeSpan MinDuration = TimeSpan.FromMinutes(15);

    private static readonly (string Ci, string Name, string Surname)[] Participants =
    [
        ("99002001", "Camila", "Demo"),
        ("99002002", "Tomás", "Demo"),
    ];

    /// <param name="Days">Días desde hoy.</param>
    /// <param name="Hours">Horas que se suman a la primera hora disponible.</param>
    private sealed record Slot(
        int Days,
        int Hours = 0,
        int Minutes = 120,
        string? Place = House,
        string? Details = null,
        bool Virtual = false,
        bool Cancelled = false,
        string Speaker = "Belén Cielo",
        bool TaughtByAccount = false
    );

    private enum Enrolled
    {
        Nobody,
        Participants,
        EveryAccount,
    }

    private sealed record Scenario(
        string Shows,
        string Module,
        int? Capacity,
        Slot[] Slots,
        Enrolled Enrolled = Enrolled.Nobody,
        bool RegistrationOpen = true,
        bool Cancelled = false
    );

    private static readonly Scenario[] Scenarios =
    [
        new("Hoy, una línea y obligatorio", "Primeros auxilios", 20, [new(0)]),
        new(
            "Hoy, inscrito y se puede cancelar",
            "Liderazgo",
            null,
            [new(0, 1, 60)],
            Enrolled.EveryAccount
        ),
        new(
            "Hoy, virtual y sin límite de cupo",
            "Comunicaciones",
            null,
            [new(0, 2, 90, Place: null, Details: "https://example.invalid/aula", Virtual: true)]
        ),
        new(
            "Tres días seguidos, con lugares y disertantes distintos",
            "Seguimiento del Ciclo de Programa",
            25,
            [
                new(1),
                new(2, Place: Hall, Speaker: "Elena Morales"),
                new(3, Details: "Patio central", Speaker: "Óscar Rivera"),
            ]
        ),
        new(
            "Dos sesiones el mismo día y otra la semana siguiente; la primera cuenta es su disertante",
            "Resolución de Conflictos",
            20,
            [new(2, 0, 60, TaughtByAccount: true), new(2, 2, 60), new(9)]
        ),
        new("Cupo lleno", "Trabajo en Equipo", 2, [new(3)], Enrolled.Participants),
        new(
            "Queda un cupo",
            "Responsabilidad legal del dirigente",
            3,
            [new(4)],
            Enrolled.Participants
        ),
        new(
            "Inscripción cerrada",
            "Técnicas de dirección del Curso Informativo",
            20,
            [new(5)],
            RegistrationOpen: false
        ),
        new(
            "Nombre largo, lugar por confirmar y sin nivel que lo exija",
            "La educación para los derechos humanos en la adolescencia",
            null,
            [new(6, Place: null)]
        ),
        new("Programación cancelada", "Organización de campamentos", 15, [new(8)], Cancelled: true),
        new(
            "Una de sus tres sesiones está cancelada",
            "El Grupo Scout",
            25,
            [new(10), new(11, Cancelled: true), new(12)]
        ),
        new(
            "Inscrito, con sesiones que pasan al mes siguiente",
            "Impacto ambiental en las actividades scouts",
            null,
            [new(14), new(28), new(42)],
            Enrolled.EveryAccount
        ),
        new("Tres líneas, el próximo mes", "Respeto y comprensión intercultural", 40, [new(35)]),
    ];

    /// <returns>Cantidad de programaciones creadas.</returns>
    public static async Task<int> SeedAsync(ScoutDbContext db, DateTimeOffset now)
    {
        await CalendarCatalogSeeder.SeedAsync(db, includeExamples: false);
        var accounts = await db
            .Users.Include(u => u.Person)
            .Where(u => u.UserStatus.Code == "ACTIVE")
            .OrderBy(u => u.Id)
            .ToListAsync();
        var names = Scenarios.Select(s => s.Module).ToArray();
        var modules = await db
            .TrainingModules.Where(m => names.Contains(m.Name))
            .ToDictionaryAsync(m => m.Name);
        var missing = names.Except(modules.Keys).ToArray();
        if (accounts.Count == 0 || missing.Length > 0)
            throw new InvalidOperationException(
                "Faltan las cuentas o los módulos iniciales"
                    + (missing.Length > 0 ? $" ({string.Join(", ", missing)})" : string.Empty)
                    + ". Ejecuta primero: dotnet run --project tools/DSC.Seeder"
            );

        await RemovePreviousAsync(db);

        var statuses = await db.TrainingModuleSessionStatuses.ToDictionaryAsync(s => s.Code);
        var sources = await db.EnrollmentSources.ToDictionaryAsync(s => s.Code);
        var facilities = await db.Facilities.ToDictionaryAsync(f => f.NormalizedName);
        var participants = await EnsureParticipantsAsync(db);
        var speaker = accounts[0];
        var first = now.ToOffset(TrainingModuleSession.BoliviaOffset).DateTime.AddHours(1);
        first = first.AddTicks(-(first.Ticks % TimeSpan.TicksPerMinute));

        foreach (var scenario in Scenarios)
        {
            var session = new TrainingModuleSession
            {
                TrainingModule = modules[scenario.Module],
                Status = statuses["OPEN"],
                Capacity = scenario.Capacity,
                IsRegistrationOpen = scenario.RegistrationOpen,
                CreatedAt = now.UtcDateTime,
            };
            session.StatusHistories.Add(
                new TrainingModuleSessionStatusHistory
                {
                    Status = statuses["OPEN"],
                    Reason = Marker,
                    ChangedAt = now.UtcDateTime,
                }
            );
            foreach (var slot in scenario.Slots)
                session.Schedules.Add(
                    CreateSchedule(slot, first, (short)(session.Schedules.Count + 1))
                );
            foreach (var person in PeopleFor(scenario.Enrolled))
                session.Enrollments.Add(
                    new TrainingModuleEnrollment
                    {
                        Person = person,
                        FormationCondition = person.FormationCondition,
                        HadAccount = person.User is not null,
                        EnrollmentSource = sources[
                            person.User is null ? "SECRETARIAT" : "AUTHENTICATED_USER"
                        ],
                        RegisteredByUser = person.User,
                        CreatedAt = now.UtcDateTime,
                        UpdatedAt = now.UtcDateTime,
                    }
                );
            db.TrainingModuleSessions.Add(session);
            await db.SaveChangesAsync();

            var cancelled = scenario
                .Slots.Select((slot, index) => (slot.Cancelled, Part: index + 1))
                .Where(item => item.Cancelled)
                .Select(item => session.Schedules.Single(s => s.PartNumber == item.Part).Id);
            foreach (var id in cancelled.ToArray())
                session.CancelSchedule(id, now, speaker.Id, "El lugar no está disponible");
            if (scenario.Cancelled)
                session.Cancel(now, statuses["CANCELLED"], speaker.Id, "Se reprogramará");
            await db.SaveChangesAsync();
            Console.WriteLine(
                $"  {session.Schedules.Min(s => s.SessionDate.ToDateTime(s.StartTime)):dd/MM/yy HH:mm}  "
                    + $"{scenario.Module}: {scenario.Shows}."
            );
        }

        return Scenarios.Length;

        IEnumerable<Person> PeopleFor(Enrolled enrolled) =>
            enrolled switch
            {
                Enrolled.Participants => participants,
                Enrolled.EveryAccount => accounts.Select(u => u.Person),
                _ => [],
            };

        TrainingModuleSchedule CreateSchedule(Slot slot, DateTime firstStart, short part)
        {
            var (start, end) = Fit(
                firstStart.AddDays(slot.Days).AddHours(slot.Hours),
                slot.Minutes
            );
            return new TrainingModuleSchedule
            {
                SessionDate = DateOnly.FromDateTime(start),
                StartTime = TimeOnly.FromDateTime(start),
                EndTime = TimeOnly.FromDateTime(end),
                PartNumber = part,
                Modality = slot.Virtual ? SessionModality.Virtual : SessionModality.InPerson,
                Facility = slot.Place is null
                    ? null
                    : facilities[Facility.NormalizeName(slot.Place)],
                CustomLocation = slot.Details,
                Instructor = slot.TaughtByAccount
                    ? new TrainingModuleInstructor
                    {
                        InstructorType = InstructorType.Internal,
                        Person = speaker.Person,
                        User = speaker,
                        InvitedAt = now.UtcDateTime,
                    }
                    : new TrainingModuleInstructor
                    {
                        InstructorType = InstructorType.External,
                        ExternalName = slot.Speaker,
                        ExternalPhone = "70000000",
                        ExternalInstitution = "Cruz Roja",
                        InvitedAt = now.UtcDateTime,
                    },
            };
        }
    }

    /// <summary>
    /// Una sesión empieza y termina el mismo día: cerca de medianoche se acorta y, si no queda tiempo, pasa
    /// al inicio del día siguiente.
    /// </summary>
    private static (DateTime Start, DateTime End) Fit(DateTime start, int minutes)
    {
        var lastMinute = start.Date.AddDays(1).AddMinutes(-1);
        if (start + MinDuration > lastMinute)
            (start, lastMinute) = (start.Date.AddDays(1), lastMinute.AddDays(1));
        var end = start.AddMinutes(minutes);
        return (start, end > lastMinute ? lastMinute : end);
    }

    private static async Task RemovePreviousAsync(ScoutDbContext db)
    {
        var mine = db.TrainingModuleSessions.Where(s =>
            s.StatusHistories.Any(h => h.Reason == Marker)
        );
        // Con asistencia o evaluaciones ya son parte de una prueba en curso: se conservan.
        var ids = await mine.Where(s =>
                s.LessonPlan == null
                && s.Schedules.All(b =>
                    b.AttendanceList == null
                    && (b.Instructor == null || !b.Instructor.Evaluations.Any())
                )
            )
            .Select(s => s.Id)
            .ToListAsync();
        var kept = await mine.CountAsync() - ids.Count;

        await db
            .TrainingModuleEnrollments.Where(e => ids.Contains(e.TrainingModuleSessionId))
            .ExecuteDeleteAsync();
        await db
            .TrainingModuleInstructors.Where(i => ids.Contains(i.Schedule.TrainingModuleSessionId))
            .ExecuteDeleteAsync();
        await db
            .TrainingModuleSchedules.Where(b => ids.Contains(b.TrainingModuleSessionId))
            .ExecuteDeleteAsync();
        await db
            .TrainingModuleSessionStatusHistories.Where(h =>
                ids.Contains(h.TrainingModuleSessionId)
            )
            .ExecuteDeleteAsync();
        await db.TrainingModuleSessions.Where(s => ids.Contains(s.Id)).ExecuteDeleteAsync();

        if (ids.Count > 0)
            Console.WriteLine($"Programaciones de demo anteriores reemplazadas: {ids.Count}.");
        if (kept > 0)
            Console.WriteLine($"Programaciones de demo con asistencia, conservadas: {kept}.");
    }

    private static async Task<List<Person>> EnsureParticipantsAsync(ScoutDbContext db)
    {
        var active = await db.PersonStatuses.SingleAsync(s => s.Code == "ACTIVE");
        var people = new List<Person>();
        foreach (var (ci, name, surname) in Participants)
        {
            var person = await db
                .Persons.Include(p => p.User)
                .FirstOrDefaultAsync(p => p.IdCard == ci && p.IdCardExtension == null);
            if (person is null)
            {
                person = new Person
                {
                    IdCard = ci,
                    FirstName = name,
                    FirstLastName = surname,
                    PersonStatus = active,
                    FormationCondition = FormationConditionCodes.Rover,
                };
                db.Persons.Add(person);
            }
            else if (person.User is not null || person.FirstName != name)
                throw new InvalidOperationException(
                    $"El Carnet de Identidad de demo {ci} ya lo usa otra persona."
                );
            people.Add(person);
        }
        return people;
    }
}
