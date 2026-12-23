using DSC.UnitTests.Application;

namespace DSC.UnitTests.Acceptance;

/// <summary>Historia 6.1 (#150).</summary>
[Trait("Category", "Acceptance")]
[Collection("Training requirements PostgreSQL 2")]
public class ThirdSubmissionAcceptanceTests(RequirementsPostgres postgres)
    : ApprovalAcceptanceHost(postgres)
{
    [Fact(DisplayName = "Escenario 1: Cumple el requisito")]
    public async Task Scenario1_TheReviewerSeesTheMetCheckWithThePresentedModules()
    {
        var bookletId = await ReadyForThirdAsync(legal, auxilios, tierra, equipos);

        await ThirdAsync(bookletId, 1, legal, auxilios, tierra);

        var check = (await ThirdSeenByReviewerAsync(bookletId)).ModuleCheck!;
        Assert.True(check.MeetsRequirement);
        Assert.Equal(
            [
                (legal, "Legal", "MANDATORY"),
                (auxilios, "Auxilios", "MANDATORY"),
                (tierra, "Tierra", "VOLUNTARY"),
            ],
            check.Modules.OrderBy(m => m.ModuleId).Select(m => (m.ModuleId, m.Name, m.Kind))
        );
    }

    [Fact(DisplayName = "Escenario 2: No cumple el requisito")]
    public async Task Scenario2_AMissingVoluntaryModuleWarnsTheReviewerWithoutBlocking()
    {
        var bookletId = await ReadyForThirdAsync(legal, auxilios);

        await ThirdAsync(bookletId, 1, legal, auxilios);

        var third = await ThirdSeenByReviewerAsync(bookletId);
        Assert.Equal("UNDER_REVIEW", third.Status);
        var check = third.ModuleCheck!;
        Assert.False(check.MeetsRequirement);
        Assert.Equal(new RequirementItem(2, 3), check.Requirement);
        Assert.Equal((2, 2), (check.MandatoryCount, check.TotalCount));
    }

    [Fact(DisplayName = "Escenario 3: Módulo de más de 2 años")]
    public async Task Scenario3_AModuleApprovedTwoYearsAndOneDayAgoIsNotPresentable()
    {
        // En Bolivia es el 06/03/2027.
        await RegisterModuleAsync(tierra, "2025-03-05");
        await RegisterModuleAsync(equipos, "2025-03-06");
        var bookletId = await ReadyForThirdAsync();

        var check = await PresentableAsync(bookletId);

        Assert.Equal([equipos], IdsOf(check));
        Assert.Equal(1, check.TotalCount);
    }

    [Fact(DisplayName = "Escenario 4: Voluntario ya usado")]
    public async Task Scenario4_AVoluntaryModuleUsedInImI_IIIsNotPresentableForImIII()
    {
        await RegisterModuleAsync(equipos);
        var bookletId = await ApprovedThirdAsync(tierra);
        await DecideAsync((bookletId, "CONFIRM"));

        var next = await StartNextAsync();

        Assert.Equal("IM III", next.LevelCode);
        Assert.Equal([equipos], IdsOf(await PresentableAsync(next.Id)));
    }

    [Fact(DisplayName = "Escenario 5: Obligatorio reutilizable")]
    public async Task Scenario5_AMandatoryModuleUsedInImI_IIIsPresentableForImIII()
    {
        var bookletId = await ApprovedThirdAsync(legal);
        await DecideAsync((bookletId, "CONFIRM"));

        var next = await StartNextAsync();

        Assert.Equal("IM III", next.LevelCode);
        var module = Assert.Single((await PresentableAsync(next.Id)).Modules);
        Assert.Equal((legal, "MANDATORY"), (module.ModuleId, module.Kind));
    }

    [Fact(DisplayName = "Escenario 6: Habilita IM III")]
    public async Task Scenario6_TheThirdSubmissionOfImI_IIEnablesImIII()
    {
        var bookletId = await ReadyForThirdAsync();
        Assert.Equal((false, null), await StartOptionAsync());

        await ThirdAsync(bookletId, 1);

        Assert.Equal((true, "IM III"), await StartOptionAsync());
        Assert.Equal("IM III", (await StartAsync(beto)).LevelCode);
    }

    private async Task<SubmissionItem> ThirdSeenByReviewerAsync(long bookletId) =>
        Assert.Single(await SubmissionsAsync(bookletId, Hugo), s => s.Number == 3);

    private async Task<(bool, string?)> StartOptionAsync()
    {
        Authenticate(ana);
        var start = (await GetAsync<MyBookletsItem>(MyBooklets)).Start;
        return (start.CanStart, start.LevelCode);
    }
}
