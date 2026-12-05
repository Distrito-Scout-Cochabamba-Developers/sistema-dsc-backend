using DSC.Domain.Entities;
using DSC.Domain.Exceptions;

namespace DSC.UnitTests.Domain;

public class PriorModuleRecordTests
{
    private static readonly DateOnly Today = new(2026, 12, 5);
    private static readonly DateTime Now = new(2026, 12, 5, 14, 20, 0, DateTimeKind.Utc);

    private static PriorModuleRecord Register(DateOnly approvalDate, string? notes = null) =>
        PriorModuleRecord.Register(42, 18, approvalDate, 301, notes, 7, Now, Today);

    [Fact]
    public void ApprovalDateTodayIsAccepted()
    {
        var record = Register(Today);

        Assert.Equal(Today, record.ApprovalDate);
        Assert.Equal(Now, record.RegisteredAt);
    }

    [Fact]
    public void FutureApprovalDateIsRejected() =>
        Assert.Throws<ApprovalDateInFutureException>(() => Register(Today.AddDays(1)));

    [Theory]
    [InlineData(null, null)]
    [InlineData("   ", null)]
    [InlineData("  Curso 2023 en La Paz ", "Curso 2023 en La Paz")]
    public void NotesAreTrimmedAndBlankBecomesNull(string? notes, string? expected) =>
        Assert.Equal(expected, Register(Today, notes).Notes);

    [Fact]
    public void NotesLongerThanLimitAreRejected() =>
        Assert.Throws<RequestValidationException>(() =>
            Register(Today, new string('x', PriorModuleRecord.NotesMaxLength + 1))
        );
}
