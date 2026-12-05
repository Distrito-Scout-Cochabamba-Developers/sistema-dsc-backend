using System.Text.Json;
using DSC.Api.Middlewares;
using DSC.Domain.Exceptions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;

namespace DSC.UnitTests.Api;

public class BranchHistoryProblemsMiddlewareTests
{
    public static TheoryData<Exception, int, string> Cases =>
        new()
        {
            {
                new InvalidBranchRecordDatesException("La fecha de inicio no puede ser futura."),
                StatusCodes.Status400BadRequest,
                "urn:dsc:branch-history:invalid-dates"
            },
            {
                new CurrentPrimaryBranchExistsException(),
                StatusCodes.Status409Conflict,
                "urn:dsc:branch-history:current-primary-exists"
            },
            {
                new BranchRecordAlreadyClosedException(),
                StatusCodes.Status409Conflict,
                "urn:dsc:branch-history:already-closed"
            },
        };

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task BranchHistoryRuleViolationsHaveAStableProblemType(
        Exception exception,
        int status,
        string type
    )
    {
        var context = new DefaultHttpContext();
        context.Request.Path = "/api/v1/me/branch-history";
        context.Response.Body = new MemoryStream();
        var middleware = new GlobalExceptionHandlingMiddleware(
            _ => throw exception,
            NullLogger<GlobalExceptionHandlingMiddleware>.Instance
        );

        await middleware.InvokeAsync(context);

        Assert.Equal(status, context.Response.StatusCode);
        context.Response.Body.Position = 0;
        using var body = await JsonDocument.ParseAsync(context.Response.Body);
        Assert.Equal(type, body.RootElement.GetProperty("type").GetString());
        Assert.Equal(exception.Message, body.RootElement.GetProperty("detail").GetString());
    }
}
