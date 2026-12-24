using DSC.Domain.Entities;
using DSC.Domain.Exceptions;
using DSC.Domain.Services;
using DSC.Domain.ValueObjects;

namespace DSC.UnitTests.Domain;

/// <summary>Historia 6.1 (#150): módulos presentables y cotejo del requisito del nivel.</summary>
public class ModuleCheckTests
{
    private static readonly DateOnly AsOf = new(2026, 12, 5);
    private static readonly TrainingLineId Line = 1;
    private static readonly TrainingLevelId ImI_II = 11;
    private static readonly TrainingLevelId ImIII = 12;

    [Fact]
    public void Scenario1_EnoughMandatoryAndTotalModulesMeetTheRequirement()
    {
        var check = Check(ImI_II, [Module(1), Module(2), Module(5)]);

        Assert.True(check.MeetsRequirement);
        Assert.Equal((2, 3), (check.MandatoryCount, check.TotalCount));
        Assert.Equal(new ModuleRequirement(2, 3), check.Requirement);
        Assert.Equal(AsOf, check.AsOf);
        Assert.Equal([(1L, true), (2L, true), (5L, false)], Kinds(check));
    }

    [Theory]
    [InlineData(1, 2)]
    [InlineData(1, 5, 6)]
    [InlineData(5, 6, 7)]
    [InlineData]
    public void Scenario2_MissingMandatoryOrTotalModulesDoNotMeetTheRequirement(params int[] ids)
    {
        Assert.False(Check(ImI_II, [.. ids.Select(id => Module(id))]).MeetsRequirement);
    }

    [Theory]
    [InlineData(2, 10, true)]
    [InlineData(3, 9, true)]
    [InlineData(4, 8, true)]
    [InlineData(1, 11, false)]
    [InlineData(2, 9, false)]
    [InlineData(4, 7, false)]
    public void ExtraMandatoryModulesReplaceVoluntaryOnesInTheTotal(
        int mandatory,
        int voluntary,
        bool meets
    )
    {
        var level = Level(ImI_II, mandatory: [1, 2, 3, 4], minimum: 2, total: 12);
        var ids = Enumerable.Range(1, mandatory).Concat(Enumerable.Range(5, voluntary));

        var check = ModuleCheck.Calculate(level, ids.Select(id => Module(id)), AsOf);

        Assert.Equal(
            (mandatory, mandatory + voluntary, meets),
            (check.MandatoryCount, check.TotalCount, check.MeetsRequirement)
        );
    }

    [Theory]
    [InlineData("2024-12-05", true)]
    [InlineData("2024-12-04", false)]
    public void Scenario3_AModuleOfMoreThanTwoYearsIsNotPresentable(string approval, bool listed)
    {
        var check = Check(ImI_II, [Module(1, approval), Module(5, approval)]);

        Assert.Equal(listed ? 2 : 0, check.TotalCount);
    }

    [Fact]
    public void Scenario4_AVoluntaryModuleUsedInAnotherLevelIsNotPresentable()
    {
        ApprovedModule[] modules = [Module(5, used: ImI_II), Module(6)];

        Assert.Equal([(6L, false)], Kinds(Check(ImIII, modules)));
        Assert.Equal([(5L, false), (6L, false)], Kinds(Check(ImI_II, modules)));
    }

    [Fact]
    public void Scenario5_AMandatoryModuleUsedInAnotherLevelIsStillPresentable()
    {
        Assert.Equal([(1L, true)], Kinds(Check(ImIII, [Module(1, used: ImI_II)])));
    }

    [Fact]
    public void TheListOfTheBookletLevelDecidesWhetherAModuleIsMandatory()
    {
        var elsewhereMandatory = Module(1, used: ImI_II);

        var check = ModuleCheck.Calculate(Level(ImIII, mandatory: [2]), [elsewhereMandatory], AsOf);

        Assert.Empty(check.Modules);
    }

    [Fact]
    public void AModuleOfAnotherLineIsNotPresentable()
    {
        Assert.Empty(Check(ImI_II, [Module(1) with { Lines = [2] }]).Modules);
    }

    [Fact]
    public void ARepeatedModuleCountsOnceWithItsLatestApproval()
    {
        var check = Check(
            ImI_II,
            [Module(5, "2025-03-01"), Module(5, "2026-03-01"), Module(5, "2020-03-01")]
        );

        Assert.Equal(new DateOnly(2026, 3, 1), Assert.Single(check.Modules).ApprovalDate);
    }

    [Fact]
    public void WithoutAConfiguredRequirementThereIsNoResult()
    {
        var level = new TrainingLevel(ImI_II, "IM I-II", "Insignia de Madera I-II", Line);

        var check = ModuleCheck.Calculate(level, [Module(1), Module(5)], AsOf);

        Assert.Null(check.Requirement);
        Assert.Null(check.MeetsRequirement);
        Assert.Equal((0, 2), (check.MandatoryCount, check.TotalCount));
    }

    [Fact]
    public void PresentingSomeModulesChecksOnlyThose()
    {
        var all = Check(ImI_II, [Module(1), Module(2), Module(5)]);

        var presented = all.Present([5, 1]);

        Assert.Equal([(1L, true), (5L, false)], Kinds(presented));
        Assert.False(presented.MeetsRequirement);
        Assert.Equal(all.Requirement, presented.Requirement);
        Assert.Empty(all.Present([]).Modules);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(1, 99)]
    public void PresentingARepeatedOrNotPresentableModuleIsRejected(int first, int second)
    {
        var all = Check(ImI_II, [Module(1), Module(2)]);

        Assert.Throws<ModuleNotPresentableException>(() => all.Present([first, second]));
    }

    private static ModuleCheck Check(TrainingLevelId levelId, ApprovedModule[] modules) =>
        ModuleCheck.Calculate(Level(levelId, mandatory: [1, 2]), modules, AsOf);

    private static IEnumerable<(long, bool)> Kinds(ModuleCheck check) =>
        check.Modules.Select(x => (x.ModuleId, x.Mandatory));

    private static ApprovedModule Module(
        long id,
        string approval = "2026-01-10",
        params TrainingLevelId[] used
    ) => new(id, $"Módulo {id}", DateOnly.Parse(approval), [Line], used);

    /// <param name="minimum">Por defecto, todos los obligatorios de la lista.</param>
    private static TrainingLevel Level(
        TrainingLevelId id,
        long[] mandatory,
        int? minimum = null,
        int total = 3
    )
    {
        var level = new TrainingLevel(id, $"L{id.Value}", "Nivel", Line);
        level.Requirements.Add(
            TrainingLevelRequirement.Create(
                id,
                total,
                minimum ?? mandatory.Length,
                [.. mandatory.Select(m => new TrainingModule { Id = m, Name = $"Módulo {m}" })]
            )
        );
        return level;
    }
}
