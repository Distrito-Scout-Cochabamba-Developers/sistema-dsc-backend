using System.Globalization;
using DSC.Application.ReviewCommission;
using Microsoft.Extensions.Configuration;

namespace DSC.Infrastructure;

/// <summary>Lee <see cref="ReviewCommissionOptions"/> de la sección <c>ReviewCommission</c>.</summary>
public static class ReviewCommissionOptionsLoader
{
    private const string Key = "ReviewCommission:InvitationValidityDays";

    public static ReviewCommissionOptions From(IConfiguration? configuration)
    {
        var value = configuration?[Key];
        if (string.IsNullOrWhiteSpace(value))
            return new ReviewCommissionOptions();

        return
            int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var days)
            && days > 0
            ? new ReviewCommissionOptions { InvitationValidityDays = days }
            : throw new InvalidOperationException(
                $"{Key} debe ser un número entero mayor que cero."
            );
    }
}
