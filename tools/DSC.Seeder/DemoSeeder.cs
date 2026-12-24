using DSC.Application.Authorization;
using DSC.Application.Interfaces;
using DSC.Domain.Entities;
using DSC.Domain.Enums;
using DSC.Domain.Services;
using DSC.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace DSC.Seeder;

/// <summary>Escenarios locales de las épicas 1, 2, 3 y 6. Se insertan juntos una sola vez.</summary>
internal sealed partial class DemoSeeder(ScoutDbContext db, DateOnly today, DemoFiles files)
{
    private sealed record Profile(
        string Ci,
        string Key,
        string Name,
        string Surname,
        string? Branch = null,
        string? Role = null,
        bool Rover = false,
        bool WithoutAccount = false
    )
    {
        internal string Username => $"demo.{Key}";
        internal string Email => $"{Username}@example.invalid";
    }

    private static readonly Profile[] Profiles =
    [
        new("99001001", "admin", "Adela", "Solís", Role: SystemRoles.Admin),
        new("99001002", "director", "David", "Montes", Role: SystemRoles.DistrictDirector),
        new("99001003", "nuevo", "Noel", "Ríos"),
        new("99001004", "dirigente", "Laura", "Vega", BranchCodes.Scouts),
        new("99001005", "disertante", "Iván", "Prado", BranchCodes.Cubs),
        new("99001006", "rover", "Luz", "Nieves", Rover: true),
        new("99001007", "sin.cuenta", "Mateo", "Luna", Rover: true, WithoutAccount: true),
        new("99001008", "asesora", "Julia", "Paz", BranchCodes.Scouts),
        new("99001009", "revisor", "Bruno", "Vidal", BranchCodes.Venturers),
        new("99001010", "revisora", "Clara", "Mora", BranchCodes.Rovers),
        new("99001011", "lote1", "Alba", "Cruz", BranchCodes.Cubs),
        new("99001012", "lote2", "Diego", "Soto", BranchCodes.Scouts),
        new("99001013", "lote3", "Elena", "Valle", BranchCodes.Venturers),
        new("99001014", "lote4", "Hugo", "Lara", BranchCodes.Rovers),
        new("99001015", "lote5", "Iris", "Reyes", BranchCodes.Scouts),
        new("99001016", "completo", "Leo", "Arias", BranchCodes.Cubs),
        new("99001017", "faltantes", "Marina", "Torres", BranchCodes.Rovers),
        new("99001018", "vencido", "Pilar", "Rojas", BranchCodes.Venturers),
        new("99001019", "sin.revisor", "Raúl", "León", BranchCodes.Scouts),
        new("99001020", "sin.asesor", "Sara", "Flores", BranchCodes.Cubs),
        new("99001021", "observado", "Ariel", "Lagos", BranchCodes.Rovers),
    ];

    internal static int PeopleCount => Profiles.Length;
    internal static int AccountCount => Profiles.Count(p => !p.WithoutAccount);
    internal static int RoleCount => Profiles.Count(p => p.Role != null);

    private readonly Dictionary<string, Person> people = [];
    private Dictionary<string, TrainingLevel> levels = null!;
    private User manager = null!;
    private User secretary = null!;

    // Las claves son estables aunque se promueva al Rover o se cierren los cuadernillos.
    internal static async Task<bool> AlreadyLoadedAsync(ScoutDbContext db)
    {
        var cards = Profiles.Select(p => p.Ci).ToArray();
        var accounts = Profiles.Where(p => !p.WithoutAccount).ToArray();
        var names = accounts.Select(p => p.Username).ToArray();
        var emails = accounts.Select(p => p.Email).ToArray();
        var existing = await db
            .Persons.Where(p =>
                cards.Contains(p.IdCard)
                || (
                    p.User != null
                    && (
                        names.Contains(p.User.Username.ToLower())
                        || emails.Contains(p.User.Email.ToLower())
                    )
                )
            )
            .Select(p => new { p.IdCard, Username = p.User == null ? null : p.User.Username })
            .ToListAsync();
        if (existing.Count == 0)
            return false;
        if (
            existing.Count == Profiles.Length
            && Profiles.All(p =>
                existing.Any(e =>
                    e.IdCard == p.Ci && (p.WithoutAccount || e.Username == p.Username)
                )
            )
        )
            return true;

        throw new InvalidOperationException(
            "Hay carnets o cuentas de demo en uso. No se modificaron esas personas; usa una base local separada."
        );
    }

    internal static async Task SeedAsync(
        ScoutDbContext db,
        IPasswordHasher hasher,
        string password,
        DateOnly today,
        string storageRoot
    )
    {
        if (db.Database.CurrentTransaction is null)
            throw new InvalidOperationException(
                "La demo requiere una transacción para los envíos."
            );

        var demo = new DemoSeeder(db, today, new DemoFiles(storageRoot));
        await demo.CreatePeopleAsync(hasher, password);
        await demo.CreateTrainingAsync();
        await demo.CreateBookletsAsync();
        await db.SaveChangesAsync();
        Console.WriteLine(
            $"Demo: {PeopleCount} personas, {AccountCount} cuentas y 5 confirmaciones pendientes."
        );
        Console.WriteLine(
            "Accesos: demo.admin, demo.director, demo.nuevo, demo.dirigente, demo.disertante, demo.rover."
        );
        Console.WriteLine(
            "Cuadernillos: demo.asesora, demo.revisor, demo.revisora y responsable.formacion."
        );
        Console.WriteLine(
            "Tercer envío: demo.completo, demo.faltantes y demo.observado. Lote: demo.lote1 a demo.lote5."
        );
        Console.WriteLine("Alertas: demo.vencido, demo.sin.revisor y demo.sin.asesor.");
    }

    private static DateTime At(DateOnly date) =>
        date.ToDateTime(new TimeOnly(16, 0), DateTimeKind.Utc);

    private async Task CreatePeopleAsync(IPasswordHasher hasher, string password)
    {
        manager = await db.Users.SingleAsync(u => u.Username == "responsable.formacion");
        secretary = await db.Users.SingleAsync(u => u.Username == "maricel.rocha");
        var activePerson = await db.PersonStatuses.SingleAsync(s => s.Code == "ACTIVE");
        var activeUser = await db.UserStatuses.SingleAsync(s => s.Code == "ACTIVE");
        var roles = await db.Roles.ToDictionaryAsync(r => r.Code);
        var branches = await db.Branches.ToDictionaryAsync(b => b.Code);
        var groups = await db.ScoutGroups.ToDictionaryAsync(g => g.Name);
        var positions = await db.ScoutPositions.ToDictionaryAsync(p => p.Code);
        levels = await db
            .TrainingLevels.Include(l => l.Requirements)
                .ThenInclude(r => r.MandatoryModules)
            .ToDictionaryAsync(l => l.Code);

        foreach (var p in Profiles)
        {
            var person = new Person
            {
                IdCard = p.Ci,
                FirstName = p.Name,
                FirstLastName = p.Surname,
                PersonStatus = activePerson,
                FormationCondition = p.Rover
                    ? FormationConditionCodes.Rover
                    : FormationConditionCodes.Leader,
                IsProfileComplete = p.Branch != null,
                BirthDate = p.WithoutAccount ? null : today.AddYears(p.Rover ? -19 : -32),
                ScoutLeader = p.Rover
                    ? null
                    : new ScoutLeader { IsSpeakerEligible = p.Key == "disertante" },
            };
            if (!p.WithoutAccount)
            {
                person.User = new User
                {
                    Username = p.Username,
                    Email = p.Email,
                    Password = hasher.Hash(password),
                    UserStatus = activeUser,
                    IsEmailVerified = true,
                };
                if (p.Role != null)
                    person.User.UserRoles.Add(
                        new UserRole { Role = roles[p.Role], ValidFrom = today }
                    );
            }
            people.Add(p.Key, person);
            db.Persons.Add(person);
        }
        await db.SaveChangesAsync();

        foreach (var p in Profiles.Where(p => p.Branch != null))
        {
            var person = people[p.Key];
            var group = p.Key switch
            {
                "revisor" => "La Salle",
                "revisora" => "Loyola",
                "asesora" => "Panda",
                _ => p.Branch == BranchCodes.Rovers ? "Tunari" : "Mafeking",
            };
            if (p.Key == "dirigente")
                person.Affiliations.Add(
                    ScoutAffiliation.Register(
                        person.Id,
                        groups["Loyola"].Id,
                        branches[BranchCodes.Cubs].Id,
                        positions["UNIT_ASSISTANT"].Id,
                        today.AddYears(-4),
                        today.AddYears(-2).AddDays(-1),
                        true,
                        today,
                        person.Affiliations
                    )
                );
            person.Affiliations.Add(
                ScoutAffiliation.Register(
                    person.Id,
                    groups[group].Id,
                    branches[p.Branch!].Id,
                    positions["UNIT_LEADER"].Id,
                    today.AddYears(-2),
                    null,
                    true,
                    today,
                    person.Affiliations
                )
            );
        }
        await db.SaveChangesAsync();

        foreach (var key in new[] { "asesora", "revisor", "revisora" })
        {
            Grant(key, "IM I-II", 5);
            Grant(key, "IM III", 4);
            Grant(key, "ASESOR_PERSONAL_FORMACION", 3);
        }
        Grant("vencido", "IM I-II", 2);
        Grant("dirigente", "NIVEL_GRUPO", 1);
        await db.SaveChangesAsync();

        foreach (var key in new[] { "asesora", "revisor", "revisora" })
        {
            var member = people[key];
            var history = member.ScoutLeader!.TrainingLevels;
            var invite = ReviewCommissionMembership.Invite(
                member.Id,
                history,
                [],
                manager.Id,
                At(today.AddYears(-2)),
                TimeSpan.FromDays(7)
            );
            invite.TryAccept(member.Id, member.User!.Id, history, invite.InvitedAt.AddHours(1));
            db.ReviewCommissionMemberships.Add(invite);
        }
        await db.SaveChangesAsync();
    }

    private void Grant(string key, string code, int yearsAgo)
    {
        var person = people[key];
        var date = today.AddYears(-yearsAgo);
        var grant = ScoutLeaderTrainingLevel.Grant(
            person.Id,
            levels[code].Id,
            TrainingLevelOrigin.ManualRegistration,
            date,
            manager.Id,
            At(date),
            null,
            "Registro de demostración",
            today,
            person.ScoutLeader!.TrainingLevels
        );
        grant.TrainingLevel = levels[code];
        db.ScoutLeaderTrainingLevels.Add(grant);
    }
}
