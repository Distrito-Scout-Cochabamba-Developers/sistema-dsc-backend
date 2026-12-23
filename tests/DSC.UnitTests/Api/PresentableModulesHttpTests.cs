using System.Net;
using System.Net.Http.Json;
using DSC.UnitTests.Application;
using Microsoft.EntityFrameworkCore;

namespace DSC.UnitTests.Api;

/// <summary>Historia 6.1 (#150): qué módulos puede presentar el dirigente en cada cuadernillo (#300).</summary>
[Collection("Training requirements PostgreSQL 4")]
public class PresentableModulesHttpTests(RequirementsPostgres postgres)
    : ThirdSubmissionHttpHost(postgres)
{
    [Fact]
    public async Task PresentableModulesAreListedForTodayWithTheirCheck()
    {
        await ApproveAsync(Recent, Legal, Auxilios, Tierra);
        // Repetido: vale la aprobación más reciente. Equipos venció ayer.
        await ApproveAsync("2026-01-01", Tierra);
        await ApproveAsync("2025-03-05", Equipos);
        var booklet = await AdvisedBookletAsync();

        var check = await PresentableAsync(booklet.Id);

        Assert.Equal(("2027-03-06", "IM I-II"), (check.AsOf, check.LevelCode));
        Assert.Equal(new RequirementItem(2, 3), check.Requirement);
        Assert.Equal(
            [
                new(Auxilios, "Auxilios", "MANDATORY", Recent),
                new(Legal, "Legal", "MANDATORY", Recent),
                new(Tierra, "Tierra", "VOLUNTARY", Recent),
            ],
            check.Modules
        );
        Assert.Equal(
            (2, 3, true),
            (check.MandatoryCount, check.TotalCount, check.MeetsRequirement)
        );
    }

    [Fact]
    public async Task OnlyTheCurrentAdvisorAndSupervisionSeeThePresentableModules()
    {
        var (booklet, _) = await UnderReviewByHugoAsync();
        var path = $"{Booklets}/{booklet.Id}/presentable-modules";
        foreach (var role in new[] { TrainingManager, AdultsCoordinator })
        {
            Authenticate(Eva, role);
            await GetAsync<ModuleCheckItem>(path);
        }
        foreach (var personId in new[] { ana, Hugo, Carla })
        {
            Authenticate(personId);
            using var forbidden = await client.GetAsync(path);
            await AssertProblemAsync(forbidden, HttpStatusCode.Forbidden, null);
        }
        Authenticate(beto);
        using (var unknown = await client.GetAsync($"{Booklets}/99999/presentable-modules"))
            await AssertProblemAsync(unknown, HttpStatusCode.NotFound, "urn:dsc:booklet:not-found");
        await ActAsync(ana, booklet.Advisory!.Id, "terminate");
        Authenticate(beto);
        using (var former = await client.GetAsync(path))
            await AssertProblemAsync(former, HttpStatusCode.Forbidden, null);
        client.DefaultRequestHeaders.Authorization = null;
        using var anonymous = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
    }

    [Fact]
    public async Task WithoutAConfiguredRequirementTheCheckHasNoResult()
    {
        await db.Database.ExecuteSqlAsync(
            $"DELETE FROM training_level_mandatory_module; DELETE FROM training_level_requirement;"
        );
        await ApproveAsync(Recent, Legal);
        var booklet = await ReadyForThirdAsync();
        Assert.Null((await PresentableAsync(booklet.Id)).MeetsRequirement);

        var check = (await ThirdAsync(booklet.Id, 1, Legal)).ModuleCheck!;

        Assert.Null(check.Requirement);
        Assert.Null(check.MeetsRequirement);
        Assert.Equal("VOLUNTARY", Assert.Single(check.Modules).Kind);
    }

    [Fact]
    public async Task AModuleThatExpiresBetweenTheQueryAndTheSubmissionIsRejected()
    {
        await ApproveAsync("2025-03-06", Tierra);
        var booklet = await ReadyForThirdAsync();
        await AssertPresentableAsync(booklet.Id, Tierra);

        now = now.AddDays(1);

        await AssertNotPresentableAsync(booklet.Id, Tierra);
    }

    [Fact]
    public async Task Scenarios4And5_AUsedVoluntaryModuleIsFreeOnlyIfItsLevelIsWithdrawn()
    {
        await ApproveAsync(Recent, Legal, Tierra);
        await UseInLevelAsync(Tierra, "IM I-II");
        var booklet = await AdvisedBookletAsync();
        Assert.Equal("IM III", booklet.LevelCode);
        await AssertPresentableAsync(booklet.Id, Legal);

        await db.Database.ExecuteSqlAsync(
            $"""
            UPDATE scout_leader_training_level
            SET withdrawn_at = now(), withdrawn_by_user_id = {GrantingUser}, withdrawal_reason = 'Error'
            WHERE person_id = {ana}
            """
        );

        await AssertPresentableAsync(booklet.Id, Legal, Tierra);
    }

    [Fact]
    public async Task Scenario6_TheThirdOfImI_IIAllowsStartingImIIIAndReservesItsVoluntaryModules()
    {
        await ApproveAsync(Recent, Legal, Tierra, Equipos);
        var first = await ReadyForThirdAsync();
        Authenticate(ana);
        Assert.Equal(
            "THIRD_SUBMISSION_REQUIRED",
            (await GetAsync<MyBookletsItem>(MyBooklets)).Start.BlockedReason
        );
        await ReviewedAsync(await ThirdAsync(first.Id, 1, Legal, Tierra));

        var second = await AnotherReadyForThirdAsync();

        Assert.Equal("IM III", second.LevelCode);
        await AssertPresentableAsync(second.Id, Legal, Equipos);
        // Su propio cuadernillo sí puede volver a presentarlo.
        await AssertPresentableAsync(first.Id, Legal, Tierra, Equipos);
        await AssertNotPresentableAsync(second.Id, Tierra);

        // Solo cuenta la última versión del tercer envío.
        await ThirdAsync(first.Id, 2, Legal, Equipos);
        await AssertPresentableAsync(second.Id, Legal, Tierra);

        Authenticate(Eva, TrainingManager, GrantingUser);
        using var closed = await client.PostAsJsonAsync(
            $"{Booklets}/{first.Id}/not-approved",
            new { reason = "La práctica no concluyó." }
        );
        Assert.Equal(HttpStatusCode.OK, closed.StatusCode);
        await AssertPresentableAsync(second.Id, Legal, Tierra, Equipos);
    }
}
