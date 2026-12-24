using DSC.Application.DTOs;

namespace DSC.UnitTests;

/// <summary>Disertante común para programaciones cuya prueba no trata del disertante.</summary>
internal static class TestInstructor
{
    public static readonly WriteTrainingModuleInstructorDto Common = new(
        "EXTERNAL",
        ExternalName: "Elena Disertante",
        ExternalPhone: "70000000"
    );
}
