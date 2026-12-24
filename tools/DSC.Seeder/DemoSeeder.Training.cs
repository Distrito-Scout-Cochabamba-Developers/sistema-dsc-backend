using DSC.Application.Files;
using DSC.Domain.Entities;
using DSC.Domain.Enums;
using DSC.Domain.Services;
using DSC.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace DSC.Seeder;

internal sealed partial class DemoSeeder
{
    private static readonly string[] Batch = ["lote1", "lote2", "lote3", "lote4", "lote5"];

    private async Task CreateTrainingAsync()
    {
        var modules = await db
            .TrainingModules.Include(m => m.ModuleLines)
            .ToDictionaryAsync(m => m.Name);
        var statuses = await db.TrainingModuleSessionStatuses.ToDictionaryAsync(s => s.Code);
        var sources = await db.EnrollmentSources.ToDictionaryAsync(s => s.Code);
        var speaker = people["disertante"];
        var sessions = new List<TrainingModuleSession>();

        TrainingModuleSession Schedule(
            string name,
            int days,
            int? capacity,
            string[] participants,
            int parts = 1,
            bool external = false,
            bool registrationOpen = true
        )
        {
            var date = today.AddDays(days);
            var created = At(date.AddDays(-21));
            var session = new TrainingModuleSession
            {
                TrainingModule = modules[name],
                Status = statuses["OPEN"],
                Capacity = capacity,
                CreatedAt = created,
                IsRegistrationOpen = registrationOpen,
            };
            for (short part = 1; part <= parts; part++)
            {
                session.Schedules.Add(
                    new TrainingModuleSchedule
                    {
                        SessionDate = date.AddDays(part - 1),
                        StartTime = new TimeOnly(9, 0),
                        EndTime = new TimeOnly(12, 0),
                        PartNumber = part,
                        PartTitle = $"Práctica {part}",
                        Modality = external ? SessionModality.Virtual : SessionModality.InPerson,
                        CustomLocation = external
                            ? "https://example.invalid/aula"
                            : "Casa Distrital Cochabamba",
                        Instructor = external
                            ? new TrainingModuleInstructor
                            {
                                InstructorType = InstructorType.External,
                                ExternalName = "Belén Cielo",
                                ExternalPhone = "70000000",
                                InvitedAt = created,
                            }
                            : new TrainingModuleInstructor
                            {
                                InstructorType = InstructorType.Internal,
                                Person = speaker,
                                User = speaker.User,
                                InvitedAt = created,
                            },
                    }
                );
            }
            foreach (var key in participants)
            {
                var person = people[key];
                var assisted = person.User == null || key == "dirigente";
                session.Enrollments.Add(
                    new TrainingModuleEnrollment
                    {
                        Person = person,
                        FormationCondition = person.FormationCondition,
                        HadAccount = person.User != null,
                        EnrollmentSource = sources[assisted ? "SECRETARIAT" : "AUTHENTICATED_USER"],
                        RegisteredByUser = assisted ? secretary : person.User,
                        CreatedAt = created.AddDays(1),
                        UpdatedAt = created.AddDays(1),
                    }
                );
            }
            db.TrainingModuleSessions.Add(session);
            sessions.Add(session);
            return session;
        }

        Schedule("Liderazgo", 3, 2, ["dirigente"], parts: 2);
        Schedule("Primeros auxilios", 7, 2, ["dirigente", "rover"]);
        Schedule("Trabajo en Equipo", 9, null, [], external: true);
        Schedule("Comunicaciones", 12, 10, [], registrationOpen: false);

        string[] participants = ["dirigente", "rover", "sin.cuenta"];
        var graded = Schedule("Comunicaciones", -9, 10, participants, parts: 3);
        var pending = Schedule("Liderazgo", -4, 10, participants, parts: 2);
        var unrecorded = Schedule("Trabajo en Equipo", -1, 10, participants);

        // Usar la misma malla y las mismas listas que en la aplicación para generar el historial.
        var level = levels["IM I-II"];
        var requirement = level.Requirements.Single(r =>
            r.RequirementType == TrainingLevelRequirement.ModulesType
        );
        var mandatory = requirement.MandatoryModules.Select(m => m.TrainingModuleId).ToHashSet();
        var curriculum = modules
            .Values.Where(m => m.BelongsTo(level.TrainingLineId))
            .OrderByDescending(m => mandatory.Contains(m.Id))
            .ThenBy(m => m.Id)
            .Take(requirement.TotalModulesCount)
            .ToArray();
        if (
            curriculum.Length != requirement.TotalModulesCount
            || curriculum.Length == 0
            || curriculum.Count(m => mandatory.Contains(m.Id))
                < requirement.MinMandatoryModulesCount
        )
            throw new InvalidOperationException(
                "La malla actual de IM I-II no permite preparar los casos de prueba. Usa una base local con la malla inicial."
            );

        var partialCount = Math.Min(2, curriculum.Length - 1);
        for (var i = 0; i < curriculum.Length; i++)
            Schedule(
                curriculum[i].Name,
                -130 - i * 3,
                20,
                i < partialCount
                    ? [.. Batch, "completo", "faltantes", "observado"]
                    : [.. Batch, "completo"]
            );

        await db.SaveChangesAsync();
        graded.CancelSchedule(
            graded.Schedules.Single(s => s.PartNumber == 2).Id,
            At(today.AddDays(-10)),
            secretary.Id,
            "Sesión suspendida por lluvia"
        );
        foreach (var session in sessions)
        {
            if (session == unrecorded)
                continue;
            foreach (
                var schedule in session.Schedules.Where(s =>
                    !s.IsCancelled && s.SessionDate < today
                )
            )
            {
                // Última sesión sin lista: permite probar el caso de cancelación posterior (#318).
                if (session == pending && schedule.PartNumber == 2)
                    continue;
                var attendance = session
                    .Enrollments.Select(e => new EnrollmentPresence(
                        e.Id,
                        session != graded || e.Person != people["dirigente"]
                    ))
                    .ToArray();
                var list = AttendanceList.Record(
                    schedule,
                    attendance,
                    speaker.User!.Id,
                    At(schedule.SessionDate),
                    today
                );
                db.AttendanceLists.Add(list);
                if (session == graded && schedule.PartNumber == 1)
                {
                    var enrollment = session.Enrollments.Single(e =>
                        e.Person == people["dirigente"]
                    );
                    db.AttendanceCorrections.AddRange(
                        list.Correct(
                            [new EnrollmentPresence(enrollment.Id, true)],
                            "Verificación de la lista",
                            secretary.Id,
                            list.RecordedAt.AddHours(1)
                        )
                    );
                }
            }
            foreach (var (id, result) in ModuleApprovalEvaluator.EvaluateProgramming(session))
            {
                var evaluated = At(session.Schedules.Max(s => s.SessionDate)).AddHours(2);
                db.ModuleApprovals.Add(ModuleApproval.Create(id, result, evaluated));
            }
        }
        await db.SaveChangesAsync();

        // El certificado antiguo queda en el historial, pero fuera del cotejo del tercer envío.
        foreach (var (key, years) in new[] { ("dirigente", 1), ("faltantes", 3) })
        {
            var registered = At(today.AddDays(-90));
            var certificate = files.Pdf(
                $"certificado-{key}",
                PriorModuleCertificate.PurposeCode,
                manager.Id,
                registered
            );
            db.Files.Add(certificate);
            await db.SaveChangesAsync();
            db.PriorModuleRecords.Add(
                PriorModuleRecord.Register(
                    people[key].Id,
                    modules["Trabajo en Equipo"].Id,
                    today.AddYears(-years),
                    certificate.Id,
                    "Certificado de prueba",
                    manager.Id,
                    registered,
                    today
                )
            );
        }
        await db.SaveChangesAsync();
    }
}
