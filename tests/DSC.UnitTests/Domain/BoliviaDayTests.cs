using DSC.Domain.Services;

namespace DSC.UnitTests.Domain;

public class BoliviaDayTests
{
    [Fact]
    public void TheBoliviaDayStartsFourHoursAfterTheUtcDay()
    {
        var start = new DateOnly(2027, 3, 7).ToBoliviaDayStartUtc();

        Assert.Equal(new DateTime(2027, 3, 7, 4, 0, 0, DateTimeKind.Utc), start);
        Assert.Equal(DateTimeKind.Utc, start.Kind);
        Assert.Equal(new DateOnly(2027, 3, 6), start.AddTicks(-1).ToBoliviaDate());
    }
}
