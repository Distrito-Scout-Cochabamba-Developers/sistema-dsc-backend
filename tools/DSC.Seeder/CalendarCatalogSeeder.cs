using DSC.Domain.Entities;
using DSC.Domain.Enums;
using DSC.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace DSC.Seeder;

/// <summary>
/// Catálogos de convocatoria/inscripción y unas sesiones de demo ancladas a hoy.
/// Idempotente: no duplica códigos ni la misma fecha+módulo.
/// </summary>
public static class CalendarCatalogSeeder
{
    public static async Task SeedAsync(
        ScoutDbContext db,
        CancellationToken cancellationToken = default,
        bool includeExamples = true
    )
    {
        await EnsureStatusAsync(db, "PLANNED", "Planificada", cancellationToken);
        await EnsureStatusAsync(db, "OPEN", "Inscripción abierta", cancellationToken);
        await EnsureStatusAsync(db, "IN_PROGRESS", "En curso", cancellationToken);
        await EnsureStatusAsync(db, "CLOSED", "Cerrada", cancellationToken);
        await EnsureStatusAsync(db, "CANCELLED", "Cancelada", cancellationToken);

        var facilityType = await EnsureFacilityTypeAsync(
            db,
            "SEDE",
            "Sede distrital",
            cancellationToken
        );
        await EnsureFacilityAsync(
            db,
            facilityType.Id,
            "CASA_DISTRITAL",
            "Casa Distrital Cochabamba",
            "Av. Heroínas, Cochabamba",
            40,
            cancellationToken
        );
        await EnsureFacilityAsync(
            db,
            facilityType.Id,
            "SALON_PRINCIPAL",
            "Salón Principal Casa Distrital",
            "Av. Heroínas, Cochabamba",
            25,
            cancellationToken
        );

        await EnsureEnrollmentSourceAsync(
            db,
            "AUTHENTICATED_USER",
            "Usuario autenticado",
            cancellationToken
        );
        await EnsureEnrollmentSourceAsync(
            db,
            "SECRETARIAT",
            "Inscripción asistida por Secretaría",
            cancellationToken
        );

        if (!includeExamples)
            return;

        var open = await db.TrainingModuleSessionStatuses.SingleAsync(
            status => status.Code == "OPEN",
            cancellationToken
        );
        var today = DateOnly.FromDateTime(DateTime.Now);

        await EnsureDemoSessionAsync(
            db,
            "Primeros auxilios",
            open.Id,
            today.AddDays(6),
            cancellationToken
        );
        await EnsureDemoSessionAsync(db, "Liderazgo", open.Id, today.AddDays(2), cancellationToken);
        await EnsureDemoSessionAsync(
            db,
            "Trabajo en Equipo",
            open.Id,
            today.AddDays(12),
            cancellationToken
        );

        Console.WriteLine(
            "Catálogo de módulos de calendario: estados, orígenes de inscripción y sesiones de demo."
        );
    }

    private static async Task EnsureStatusAsync(
        ScoutDbContext db,
        string code,
        string name,
        CancellationToken cancellationToken
    )
    {
        if (
            await db.TrainingModuleSessionStatuses.AnyAsync(
                status => status.Code == code,
                cancellationToken
            )
        )
            return;

        db.TrainingModuleSessionStatuses.Add(
            new TrainingModuleSessionStatus
            {
                Code = code,
                Name = name,
                Description = name,
            }
        );
        await db.SaveChangesAsync(cancellationToken);
    }

    private static async Task<FacilityType> EnsureFacilityTypeAsync(
        ScoutDbContext db,
        string code,
        string name,
        CancellationToken cancellationToken
    )
    {
        var existing = await db.FacilityTypes.FirstOrDefaultAsync(
            type => type.Code == code,
            cancellationToken
        );
        if (existing is not null)
            return existing;

        var created = new FacilityType
        {
            Code = code,
            Name = name,
            Description = name,
        };
        db.FacilityTypes.Add(created);
        await db.SaveChangesAsync(cancellationToken);
        return created;
    }

    private static async Task EnsureFacilityAsync(
        ScoutDbContext db,
        short facilityTypeId,
        string code,
        string name,
        string? address,
        short? capacity,
        CancellationToken cancellationToken
    )
    {
        if (await db.Facilities.AnyAsync(facility => facility.Code == code, cancellationToken))
            return;

        db.Facilities.Add(
            new Facility
            {
                FacilityTypeId = facilityTypeId,
                Code = code,
                Name = name,
                PhysicalAddress = address,
                Capacity = capacity,
                IsActive = true,
            }
        );
        await db.SaveChangesAsync(cancellationToken);
    }

    private static async Task EnsureEnrollmentSourceAsync(
        ScoutDbContext db,
        string code,
        string name,
        CancellationToken cancellationToken
    )
    {
        if (await db.EnrollmentSources.AnyAsync(source => source.Code == code, cancellationToken))
            return;

        db.EnrollmentSources.Add(
            new EnrollmentSource
            {
                Code = code,
                Name = name,
                Description = name,
            }
        );
        await db.SaveChangesAsync(cancellationToken);
    }

    private static async Task EnsureDemoSessionAsync(
        ScoutDbContext db,
        string moduleName,
        short openStatusId,
        DateOnly sessionDate,
        CancellationToken cancellationToken
    )
    {
        var module = await db.TrainingModules.FirstOrDefaultAsync(
            item => item.Name == moduleName,
            cancellationToken
        );
        if (module is null)
            return;

        var exists = await db.TrainingModuleSessions.AnyAsync(
            session =>
                session.TrainingModuleId == module.Id
                && session.Schedules.Any(block => block.SessionDate == sessionDate),
            cancellationToken
        );
        if (exists)
            return;

        db.TrainingModuleSessions.Add(
            new TrainingModuleSession
            {
                TrainingModuleId = module.Id,
                TrainingModuleSessionStatusId = openStatusId,
                IsRegistrationOpen = true,
                Schedules =
                [
                    new TrainingModuleSchedule
                    {
                        SessionDate = sessionDate,
                        StartTime = new TimeOnly(8, 30),
                        EndTime = new TimeOnly(12, 30),
                        PartNumber = 1,
                        Modality = SessionModality.InPerson,
                        Instructor = new TrainingModuleInstructor
                        {
                            InstructorType = InstructorType.External,
                            ExternalName = "Disertante de demostración",
                            ExternalPhone = "70000000",
                        },
                    },
                ],
            }
        );
        await db.SaveChangesAsync(cancellationToken);
        Console.WriteLine($"  Convocatoria demo: {moduleName} el {sessionDate:yyyy-MM-dd}.");
    }
}
