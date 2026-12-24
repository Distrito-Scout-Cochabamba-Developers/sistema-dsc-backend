using DSC.Domain.Entities;
using DSC.Domain.Exceptions;

namespace DSC.UnitTests.Domain;

public class TrainingLevelRequirementTests
{
    [Fact]
    public void InsigniaDeMaderaI_II_RequiresTwelveModulesWithAtLeastTwoOfFourMandatoryModules()
    {
        var requirement = TrainingLevelRequirement.Create(
            1,
            12,
            2,
            ScoutTrainingCatalog.Mandatory()
        );

        Assert.Equal(12, requirement.TotalModulesCount);
        Assert.Equal(2, requirement.MinMandatoryModulesCount);
        Assert.Equal(
            new[]
            {
                "Ciclo de programa",
                "Impacto ambiental en actividades Scouts",
                "Primeros auxilios",
                "Responsabilidad legal del dirigente",
            },
            requirement.MandatoryModules.Select(link => link.TrainingModule.Name).Order()
        );
    }

    [Theory]
    [InlineData(-1, 2)]
    [InlineData(12, -1)]
    [InlineData(1, 2)]
    [InlineData(12, 5)]
    public void InvalidCounts_LeaveInsigniaDeMaderaConfigurationUnchanged(int total, int minimum)
    {
        var requirement = TrainingLevelRequirement.Create(
            1,
            12,
            2,
            ScoutTrainingCatalog.Mandatory()
        );

        Assert.Throws<DomainException>(() =>
            requirement.ConfigureCurricularModules(total, minimum, ScoutTrainingCatalog.Mandatory())
        );

        Assert.Equal(12, requirement.TotalModulesCount);
        Assert.Equal(2, requirement.MinMandatoryModulesCount);
        Assert.Equal(
            new long[] { 1, 2, 3, 4 },
            requirement.MandatoryModules.Select(link => link.TrainingModuleId).Order()
        );
    }

    [Theory]
    [InlineData(2, 2, true)]
    [InlineData(2, 1, false)]
    [InlineData(0, 0, true)]
    public void OnlyEligibleModulesOfTheLevelLineCanReachTheMinimum(
        int minimum,
        int inLine,
        bool reachable
    )
    {
        var modules = ScoutTrainingCatalog.Mandatory();
        for (var i = 0; i < modules.Length; i++)
            modules[i].ModuleLines.Add(new() { TrainingLineId = i < inLine ? 1 : 2 });

        var requirement = TrainingLevelRequirement.Create(1, 12, minimum, modules);

        Assert.Equal(inLine, requirement.CountEligibleIn(1));
        Assert.Equal(reachable, requirement.IsMinimumReachableIn(1));
    }

    [Theory]
    [InlineData("null-selection")]
    [InlineData("null-module")]
    [InlineData("unpersisted-module")]
    [InlineData("duplicate-first-aid")]
    public void InvalidModuleSelection_DoesNotChangeExistingRequirements(string scenario)
    {
        var requirement = TrainingLevelRequirement.Create(
            1,
            12,
            2,
            ScoutTrainingCatalog.Mandatory()
        );
        TrainingModule[]? selection = scenario switch
        {
            "null-selection" => null,
            "null-module" => [null!],
            "unpersisted-module" => [new() { Name = "Tribu Tierra" }],
            "duplicate-first-aid" =>
            [
                ScoutTrainingCatalog.Mandatory()[2],
                ScoutTrainingCatalog.Mandatory()[2],
            ],
            _ => throw new ArgumentOutOfRangeException(nameof(scenario)),
        };
        Assert.Throws<DomainException>(() =>
            requirement.ConfigureCurricularModules(12, 2, selection!)
        );
        Assert.Equal(12, requirement.TotalModulesCount);
        Assert.Equal(2, requirement.MinMandatoryModulesCount);
        Assert.Equal(
            new long[] { 1, 2, 3, 4 },
            requirement.MandatoryModules.Select(link => link.TrainingModuleId).Order()
        );
    }
}

internal static class ScoutTrainingCatalog
{
    internal const string LevelCode = "IM-I-II";

    internal static TrainingModule[] Mandatory() =>
        [
            new() { Id = 1, Name = "Responsabilidad legal del dirigente" },
            new() { Id = 2, Name = "Impacto ambiental en actividades Scouts" },
            new() { Id = 3, Name = "Primeros auxilios" },
            new() { Id = 4, Name = "Ciclo de programa" },
        ];

    internal static TrainingModule[] Voluntary() =>
        [
            new() { Id = 5, Name = "Tribu Tierra" },
            new() { Id = 6, Name = "Para llegar a ser 24" },
            new() { Id = 7, Name = "El sistema de equipos" },
        ];

    internal static long[] MandatoryIds => [1L, 2L, 3L, 4L];
}
