using DSC.Domain.Entities;
using DSC.Domain.Enums;
using DSC.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace DSC.Seeder;

/// <summary>
/// Programaciones para revisar la interfaz, una por cada estado visible: empiezan una hora después de
/// ejecutarse, salvo las de asistencia, que están en curso o acaban de terminar.
/// </summary>
public static class CalendarDemoSeeder
{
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

    private sealed record AttendanceScenario(
        string Shows,
        string Module,
        string Speaker,
        bool Finished = false
    );

    private static readonly AttendanceScenario[] AttendanceScenarios =
    [
        new(
            "En curso, la dicta demo.disertante",
            "Planificación de actividades",
            "demo.disertante"
        ),
        new("En curso, la dicta demo.dirigente", "Escultismo para todos", "demo.dirigente"),
        new(
            "Terminada y sin asistencia, la dictó demo.disertante",
            "Los derechos del niño",
            "demo.disertante",
            Finished: true
        ),
    ];

    private static readonly string[] AttendanceParticipants = ["demo.nuevo", "demo.rover"];

    /// <summary>Requiere los catálogos y las cuentas de <see cref="DemoSeeder"/>.</summary>
    public static async Task SeedAsync(ScoutDbContext db, DateTimeOffset now)
    {
        var accounts = await db
            .Users.Include(u => u.Person)
            .Where(u => u.UserStatus.Code == "ACTIVE")
            .OrderBy(u => u.Id)
            .ToListAsync();
        var names = Scenarios
            .Select(s => s.Module)
            .Concat(AttendanceScenarios.Select(s => s.Module))
            .ToArray();
        var modules = await db
            .TrainingModules.Where(m => names.Contains(m.Name))
            .ToDictionaryAsync(m => m.Name);

        var statuses = await db.TrainingModuleSessionStatuses.ToDictionaryAsync(s => s.Code);
        var sources = await db.EnrollmentSources.ToDictionaryAsync(s => s.Code);
        var facilities = await db.Facilities.ToDictionaryAsync(f => f.NormalizedName);
        var participants = await CreateParticipantsAsync(db);
        var speaker = accounts[0];
        var current = now.ToOffset(TrainingModuleSession.BoliviaOffset).DateTime;
        current = current.AddTicks(-(current.Ticks % TimeSpan.TicksPerMinute));
        var first = current.AddHours(1);

        foreach (var scenario in AttendanceScenarios)
        {
            var (start, end) = scenario.Finished ? JustFinished(current) : InProgress(current);
            var session = CreateSession(
                scenario.Module,
                null,
                now.AddDays(-7),
                [
                    .. participants,
                    .. accounts
                        .Where(u => AttendanceParticipants.Contains(u.Username))
                        .Select(u => u.Person),
                ]
            );
            session.Schedules.Add(
                new TrainingModuleSchedule
                {
                    SessionDate = DateOnly.FromDateTime(start),
                    StartTime = TimeOnly.FromDateTime(start),
                    EndTime = TimeOnly.FromDateTime(end),
                    Facility = facilities[Facility.NormalizeName(House)],
                    Instructor = TaughtBy(accounts.Single(u => u.Username == scenario.Speaker)),
                }
            );
            await db.SaveChangesAsync();
            Console.WriteLine(
                $"  {start:dd/MM/yy HH:mm}-{end:HH:mm}  {scenario.Module}: {scenario.Shows}."
            );
        }

        foreach (var scenario in Scenarios)
        {
            var session = CreateSession(
                scenario.Module,
                scenario.Capacity,
                now,
                PeopleFor(scenario.Enrolled),
                scenario.RegistrationOpen
            );
            foreach (var slot in scenario.Slots)
                session.Schedules.Add(
                    CreateSchedule(slot, first, (short)(session.Schedules.Count + 1))
                );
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

        TrainingModuleSession CreateSession(
            string module,
            int? capacity,
            DateTimeOffset createdAt,
            IEnumerable<Person> enrolled,
            bool registrationOpen = true
        )
        {
            var session = new TrainingModuleSession
            {
                TrainingModule = modules[module],
                Status = statuses["OPEN"],
                Capacity = capacity,
                IsRegistrationOpen = registrationOpen,
                CreatedAt = createdAt.UtcDateTime,
            };
            session.StatusHistories.Add(
                new TrainingModuleSessionStatusHistory
                {
                    Status = statuses["OPEN"],
                    ChangedAt = createdAt.UtcDateTime,
                }
            );
            foreach (var person in enrolled)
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
                        CreatedAt = createdAt.UtcDateTime,
                        UpdatedAt = createdAt.UtcDateTime,
                    }
                );
            db.TrainingModuleSessions.Add(session);
            return session;
        }

        TrainingModuleInstructor TaughtBy(User user) =>
            new()
            {
                InstructorType = InstructorType.Internal,
                Person = user.Person,
                User = user,
                InvitedAt = now.UtcDateTime,
            };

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
                    ? TaughtBy(speaker)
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

    /// <summary>Desde hace una hora y durante tres más, sin salir del día actual.</summary>
    private static (DateTime Start, DateTime End) InProgress(DateTime now)
    {
        var start = now.AddHours(-1);
        var end = now.AddHours(3);
        var lastMinute = now.Date.AddDays(1).AddMinutes(-1);
        return (start < now.Date ? now.Date : start, end > lastMinute ? lastMinute : end);
    }

    /// <summary>Terminó hace media hora; si cruzaría la medianoche, terminó al final del día anterior.</summary>
    private static (DateTime Start, DateTime End) JustFinished(DateTime now)
    {
        var end = now.AddMinutes(-30);
        if (end.AddHours(-2) < now.Date)
            end = now.Date.AddMinutes(-1);
        return (end.AddHours(-2), end);
    }

    private static async Task<List<Person>> CreateParticipantsAsync(ScoutDbContext db)
    {
        var active = await db.PersonStatuses.SingleAsync(s => s.Code == "ACTIVE");
        var people = Participants
            .Select(p => new Person
            {
                IdCard = p.Ci,
                FirstName = p.Name,
                FirstLastName = p.Surname,
                PersonStatus = active,
                FormationCondition = FormationConditionCodes.Rover,
            })
            .ToList();
        db.Persons.AddRange(people);
        return people;
    }
}
