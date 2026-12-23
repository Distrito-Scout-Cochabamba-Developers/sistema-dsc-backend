using System.Globalization;
using DSC.Application.ReviewCommission;
using Microsoft.Extensions.Configuration;

namespace DSC.Infrastructure;

/// <summary>Lee <see cref="ReviewCommissionOptions"/> de la sección <c>ReviewCommission</c>.</summary>
public static class ReviewCommissionOptionsLoader
{
    private const string Section = "ReviewCommission";

    public static ReviewCommissionOptions From(IConfiguration? configuration) =>
        new()
        {
            InvitationValidityDays = ReadDays(
                configuration,
                nameof(ReviewCommissionOptions.InvitationValidityDays),
                ReviewCommissionOptions.DefaultInvitationValidityDays
            ),
            ReviewDays = ReadDays(
                configuration,
                nameof(ReviewCommissionOptions.ReviewDays),
                ReviewCommissionOptions.DefaultReviewDays
            ),
        };

    private static int ReadDays(IConfiguration? configuration, string name, int defaultDays)
    {
        var key = $"{Section}:{name}";
        var value = configuration?[key];
        if (string.IsNullOrWhiteSpace(value))
            return defaultDays;

        return
            int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var days)
            && days > 0
            ? days
            : throw new InvalidOperationException(
                $"{key} debe ser un número entero mayor que cero."
            );
    }
}
