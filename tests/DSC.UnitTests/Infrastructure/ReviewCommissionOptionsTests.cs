using DSC.Application.ReviewCommission;
using DSC.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace DSC.UnitTests.Infrastructure;

public class ReviewCommissionOptionsTests
{
    [Fact]
    public void MissingSectionUsesSevenDaysByDefault()
    {
        var options = Resolve([]);

        Assert.Equal(7, options.InvitationValidityDays);
        Assert.Equal(TimeSpan.FromDays(7), options.InvitationValidity);
    }

    [Fact]
    public void InvitationValidityDaysIsConfigurable()
    {
        var options = Resolve(new() { ["ReviewCommission:InvitationValidityDays"] = "10" });

        Assert.Equal(10, options.InvitationValidityDays);
        Assert.Equal(TimeSpan.FromDays(10), options.InvitationValidity);
    }

    [Fact]
    public void ReviewDaysAreFourteenByDefaultAndConfigurable()
    {
        Assert.Equal(14, Resolve([]).ReviewDays);
        Assert.Equal(20, Resolve(new() { ["ReviewCommission:ReviewDays"] = "20" }).ReviewDays);
        var ex = Assert.Throws<InvalidOperationException>(() =>
            Resolve(new() { ["ReviewCommission:ReviewDays"] = "0" })
        );
        Assert.Contains("ReviewCommission:ReviewDays", ex.Message);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-3")]
    [InlineData("siete")]
    public void InvalidInvitationValidityDaysNamesTheOffendingKey(string value)
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            Resolve(new() { ["ReviewCommission:InvitationValidityDays"] = value })
        );

        Assert.Contains("ReviewCommission:InvitationValidityDays", ex.Message);
    }

    private static ReviewCommissionOptions Resolve(Dictionary<string, string?> settings)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(
            new ConfigurationBuilder().AddInMemoryCollection(settings).Build()
        );
        services.AddInfrastructure();
        using var provider = services.BuildServiceProvider();
        return provider.GetRequiredService<ReviewCommissionOptions>();
    }
}
